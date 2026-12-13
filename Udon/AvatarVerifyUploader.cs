using UdonSharp;
using UnityEngine;
using VRC.SDK3.Data;
using VRC.SDK3.Persistence;
using VRC.SDK3.StringLoading;
using VRC.SDKBase;
using VRC.Udon.Common.Interfaces;

/// <summary>
/// Sends the LOCAL player's settled avatar stats (Tri, VRAM, Mat) to Cloudflare Worker + D1
/// using a single pre-baked VRCUrl (Option A: 1-Request, no PC helper required).
///
/// How it avoids duplicates (two layers, each covering what the other cannot):
///   1. Owner-only: each player's client uploads only its own avatar (never remote players).
///   2. Layer 1 — this client, THIS world, forever: every bucket this player has already uploaded is
///      remembered in VRChat Persistence (PlayerData) as a bitset, so rejoining, a new instance or a
///      later day never re-sends the same bucket. Tied to the VRChat account, so changing IP is fine.
///      Scope limit: PlayerData is per world, so it cannot see uploads made from a different world.
///   3. Layer 2 — across worlds: Cloudflare D1 enforces UNIQUE(dedup_key). That key is the only thing
///      shared between worlds, and the only identity it has is a hashed IP — see CloudflareWorker.
///
/// Neither layer can tell two different avatars that land in the same bucket apart: dedup is per
/// (player, bucket), not per avatar.
///
/// Setup:
///   Run Tools > projectG > Avatar Verify > Configure Cloudflare Uploader in Unity Editor
///   to populate packedUrls (294 pre-baked VRCUrl entries for https://projectg-vrc.com/api/v1/scan/{t}-{v}-{m}).
///
/// Note: Players must have "Allow Untrusted URLs" enabled in VRChat settings for custom domains.
/// </summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class AvatarVerifyUploader : UdonSharpBehaviour
{
    // Bucket contract — MUST match CloudflareUploaderSetup.cs and CloudflareWorker/src/index.ts
    // Tier layout "Formula B": boundaries follow VRChat's official PC Avatar Performance Ranks,
    // with the Very Poor range split further because most PC avatars land there.
    // Total combinations = 7 * 7 * 6 = 294 VRCUrls (was 3,200).
    public const int TriBuckets = 7;
    public const int VramBuckets = 7;
    public const int MatBuckets = 6;
    public const int TotalUrls = TriBuckets * VramBuckets * MatBuckets;

    [Header("Settings")]
    [Tooltip("Master switch to enable/disable uploading.")]
    public bool uploadEnabled = true;

    [Tooltip("Also upload when AvatarVerifyScanner times out and marks stats as approx (avStatus == 2).")]
    public bool includeApprox = false;

    [Tooltip("How often to check local AvatarVerifyPlayerSync for settled readings (seconds).")]
    public float checkInterval = 2f;

    [Tooltip("Minimum seconds between uploads (must stay >= 5s due to VRChat VRCStringDownloader rate limit).")]
    public float minSendCooldown = 6f;

    [Tooltip("Mesh VRAM bytes per triangle — matches AvatarVerifyScanner.meshBytesPerTriangle (78 B).")]
    public float meshBytesPerTriangle = 78f;

    [Tooltip("Log upload status to VRChat output log for debugging.")]
    public bool debugLog = false;

    [Header("Ignore avatars that have not loaded yet")]
    [Tooltip("Skip the upload while the avatar has fewer triangles than this. VRChat's loading " +
             "placeholder measured 68. Keep well below any real avatar.")]
    public int minTriangles = 500;

    [Tooltip("Skip the upload while the avatar renders fewer material slots than this. A loaded " +
             "avatar always has at least one.")]
    public int minMaterials = 1;

    [Header("One record per avatar, not per outfit")]
    [Tooltip("Toggling clothes restarts the scan, so without this each outfit becomes its own row in " +
             "the database. On: report the heaviest numbers seen since the player last actually " +
             "swapped avatars, and never add a lighter row for the same avatar.")]
    public bool trackAvatarPeak = true;

    [Tooltip("Recognise an avatar this player wore before in this world, so switching to another avatar " +
             "and back does not add another row. Recognition uses the skeleton's limb proportions, which " +
             "outfit toggles, avatar scaling and pose do not change. Avatars built on the same base body " +
             "share a skeleton and are therefore treated as the same avatar.")]
    public bool rememberAvatarBodies = true;

    [Header("Layer 1 — remember what was already sent (VRChat Persistence)")]
    [Tooltip("Remember uploaded buckets in PlayerData so rejoining this world never re-sends them. " +
             "Off: dedup only lasts for the current session (the old behaviour).")]
    public bool persistSentBuckets = true;

    [Tooltip("Raise this by one and re-upload the world to forget what every player has already sent, " +
             "so they upload again. Use it after wiping the D1 table, otherwise players whose buckets " +
             "are still remembered never refill it. VRChat has no API to delete PlayerData, so the " +
             "stored bitset is zeroed instead.")]
    public int dataEpoch = 2;

    [Header("Pre-baked URLs (filled by Tools > projectG > Avatar Verify > Configure Cloudflare Uploader)")]
    public VRCUrl[] packedUrls;

    // ---- error reporting contract ---------------------------------------------------------------
    // Udon cannot build a URL at runtime, so a reported error is just "which pre-baked error URL did
    // this client fetch". errorUrls[code - 1] must be {base}/error/{code}, filled by the same Editor
    // menu that fills packedUrls.
    public const int ErrAvatarUnavailable = 1;      // no usable reading for the local avatar at all
    public const int ErrScanNeverSettled = 2;       // scanned, but the numbers never stopped moving
    public const int ErrPersistenceUnavailable = 3; // PlayerData never restored, so dedup is weaker
    public const int ErrNameUploadStopped = 4;      // name gave up this session (collisions / failures)
    public const int ErrStatUploadStopped = 5;      // exact numbers gave up this session (same reasons)
    public const int ErrStatQueueOverflow = 6;      // more than MaxQueuedStats avatars waiting; oldest dropped
    public const int ErrUnexpected = 7;             // a state that should be impossible: bad reading, bucket
                                                    // index out of range, unreadable replies, URLs missing
    public const int ErrorCodeCount = 7;
    // Codes up to this one describe the scanner itself and only go out while there is no reading to
    // upload. Later codes are about the upload pipeline, which runs while readings are fine, so they
    // take any slot the bucket upload leaves free.
    private const int LastScannerErrorCode = 3;

    [Header("Error reporting (fills from the same Editor menu as packedUrls)")]
    [Tooltip("Report to the Worker when this client cannot measure its own avatar. Each code is sent " +
             "at most once per session and never competes with a real upload.")]
    public bool reportErrors = true;
    [Tooltip("errorUrls[code - 1] = {base}/error/{code}. Leave empty to disable error reporting.")]
    public VRCUrl[] errorUrls;

    // ---- player name contract (agreed with the Worker) --------------------------------------------
    // Udon cannot put the name in a URL, so it is sent one UTF-8 byte at a time: nameByteUrls[b] fetches
    // /name/b/{b as two lower-case hex digits}. The Worker appends each byte to a draft kept per client
    // and every name route replies with
    //   {"ok":..., "draft_hex":"<draft so far>", "draft_age_s":<seconds since it changed>,
    //    "names_hex":["<confirmed names for this client>", ...]}
    // so the game always knows exactly what the server holds. /name/done confirms the draft only after
    // the game has checked it matches the real name; /name/reset clears a draft that went wrong.
    // Because progress lives on the server, an interrupted name resumes in a later session or world.
    [Header("Player name (sent in the background, one byte per free request)")]
    [Tooltip("Master switch for sending every player's VRChat display name automatically (no in-world " +
             "button). Turn off here to stop collecting names in this world.")]
    public bool sendPlayerName = true;
    [Tooltip("256 entries; nameByteUrls[b] = {base}/name/b/{b as 2 lower-case hex digits}.")]
    public VRCUrl[] nameByteUrls;
    public VRCUrl nameStatusUrl;
    public VRCUrl nameDoneUrl;
    public VRCUrl nameResetUrl;

    // ---- exact numbers contract (agreed with the Worker) ------------------------------------------
    // After a bucket is confirmed, the exact numbers behind it follow as one 8-byte record (v2), sent
    // with the same byte-at-a-time method as the name but through its own URL set, so a name and a
    // record from two people on one connection can never mix. Big-endian, 64 bits:
    //   tri  24 bits, 0..16777215   b0 = tri>>16, b1 = tri>>8, b2 = tri
    //   vram 12 bits, whole MB 0..4095   b3 = vram>>4
    //   mat  12 bits, 0..4095       b4 = (vram&15)<<4 | mat>>8, b5 = mat
    //   avatar id 16 bits           b6 = id>>8, b7 = id
    //     A hash of the coarsened limb proportions and eye height, so the same avatar gets the same id
    //     in any world without sending the measurements themselves. 0x0000 = no humanoid skeleton
    //     (the Worker stores avatar_id = null); a real hash of 0 is moved to 0x0001.
    // The Worker also still accepts the 6-byte v1 record (no avatar id).
    // Every /stat route (and /scan, /name) replies with "stat_draft_hex" and "stat_draft_age_s", so the
    // usual case needs no separate status request. /stat/done commits only after the game has checked
    // the echoed draft matches the record exactly.
    [Header("Exact numbers (sent in the background after the bucket)")]
    [Tooltip("Also send the exact triangle / VRAM / material numbers behind each uploaded bucket.")]
    public bool sendExactStats = true;
    [Tooltip("256 entries; statByteUrls[b] = {base}/stat/b/{b as 2 lower-case hex digits}.")]
    public VRCUrl[] statByteUrls;
    public VRCUrl statStatusUrl;
    public VRCUrl statDoneUrl;
    public VRCUrl statResetUrl;

    // ---- 4-channel transport (contract v3, agreed with the Worker) ---------------------------------
    // Replaces the per-connection name / stat drafts above, which two people on one connection could
    // mix. The Worker leases one of 4 channels per client (claimed by /visit or /ch/claim); name and
    // stat items both go through that one channel, one item at a time:
    //   payload bytes, then 2 check bytes = CRC-16/CCITT-FALSE(payload || commit_seq u16be) XOR nonce,
    //   then done-stat / done-name. The Worker commits only if lease, draft and check all match.
    //   stat payload 8 B: tri 24 | vram 12 | mat 10 (1023 = ">=1023") | event 2 | avatar id 16
    //   tag payload: entry 2 B {hi}{lo}, switch 3 B 02 {hi}{lo}
    //   name payload: FE + one byte per char (Thai U+0E00..0E7F -> 0x80+offset, ASCII as is), or UTF-8
    // Every reply carries lease_gen / rev / commit_seq; outcomes the game must read come back as
    // HTTP 200 with ok:false and an error code (Udon never sees the body of a 4xx).
    // The legacy name/stat URL fields above are left empty by the setup tool once this is filled.
    [Header("4-channel transport (filled by Tools > projectG > Avatar Verify > Configure Cloudflare Uploader)")]
    public VRCUrl chClaimUrl;
    [Tooltip("1024 entries; chByteUrls[ch * 256 + b] = {base}/s/{ch}/{b as 2 lower-case hex digits}.")]
    public VRCUrl[] chByteUrls;
    public VRCUrl[] chStatusUrls;
    public VRCUrl[] chResetUrls;
    public VRCUrl[] chDoneStatUrls;
    public VRCUrl[] chDoneNameUrls;

    [Header("Visit signal (one request per world join)")]
    [Tooltip("Tell the Worker once per session that this connection entered the world.")]
    public bool sendVisit = true;
    [Tooltip("{base}/visit or {base}/visit/{worldTag}. Leave empty to send no visits (older scenes).")]
    public VRCUrl visitUrl;

    // Lower bounds for each bucket (index i is selected when value >= threshold[i]).
    // The +1 / +0.001 offsets keep the rank boundaries INCLUSIVE, matching the Worker's labels:
    // 32,000 tris is "<=32k" (bucket 0), 32,001 is "32k-70k" (bucket 1).
    // Worker labels: <=32k | 32k-70k | 70k-150k | 150k-250k | 250k-300k | 300k-500k | >500k
    private int[] triThresholds = {
        0, 32001, 70001, 150001, 250001, 300001, 500001
    };

    // Worker labels: <=40MB | 40-75MB | 75-110MB | 110-150MB | 150-250MB | 250-400MB | >400MB
    private float[] vramThresholds = {
        0f, 40.001f, 75.001f, 110.001f, 150.001f, 250.001f, 400.001f
    };

    // Worker labels: <=4 | 5-8 | 9-16 | 17-32 | 33-64 | >64
    private int[] matThresholds = {
        0, 5, 9, 17, 33, 65
    };

    private AvatarVerifyPlayerSync myAvatar;
    private int lastSentIndex = -1;
    private short attemptedGen = -1;
    private byte attemptedStatus = 0;
    private float lastSendTime = -100f;
    private bool requestInFlight = false;
    private int pendingIndex = -1;
    private short pendingGen = -1;
    private byte pendingStatus = 0;
    private const float RequestTimeoutSeconds = 30f;

    // All waits below are measured from joinTime, NOT from raw Time.time: Time.time counts from when
    // the VRChat client launched, so comparing against it made every wait expire instantly for anyone
    // who had been in other worlds first.
    private float joinTime = 0f;
    private const float RestoreWaitSeconds = 30f;   // how long to wait for OnPlayerRestored
    private const float AvatarWaitSeconds = 45f;    // how long to wait for the real avatar to load
    private bool restoreTimedOut = false;           // stopped waiting, but a late restore is still used
    private bool sawLocalAvatarLoad = false;        // OnAvatarChanged fired for the local player
    private bool unavailableReported = false;       // "cannot check this avatar" already logged once

    // Errors #1 and #2 fire only when the condition has held CONTINUOUSLY for this long. Measuring from
    // joining the world was wrong: anyone who swapped avatars after the first 75 s was reported the
    // moment VRChat showed its loading placeholder, although the real avatar arrived seconds later.
    private const float ErrorPersistSeconds = 60f;
    private float lowSince = -1f;           // first time the current low reading was seen, -1 = none
    private float unsettledSince = -1f;     // first time the current unsettled reading was seen
    // What the in-flight request was, so its reply is handled by the right part of the uploader.
    private const int KindData = 0;
    private const int KindError = 1;
    private const int KindNameStatus = 2;
    private const int KindNameByte = 3;
    private const int KindNameDone = 4;
    private const int KindNameReset = 5;
    private const int KindStatStatus = 6;
    private const int KindStatByte = 7;
    private const int KindStatDone = 8;
    private const int KindStatReset = 9;
    private const int KindVisit = 10;
    private const int KindClaim = 11;

    // Channel lease (contract v3). chIndex < 0 = no channel; name and stat requests claim one first.
    private const int ChannelCount = 4;
    private const int CheckBytes = 2;
    private const int MaxWireBytes = 128;       // Worker draft limit, payload + check bytes
    private const float ClaimRetryFallbackSeconds = 15f;
    private int chIndex = -1;
    private int chLeaseGen = 0;
    private int chNonce = 0;
    private int chCommitSeq = 0;
    private int chRev = -1;
    private float chWaitUntil = 0f;
    private bool chDraftEmpty = false;          // the channel draft is known to be empty right now
    private float chClaimTime = -1000f;
    private bool chActive = false;              // a byte landed: the lease is active (600 s), not pending (45 s)
    private const float PendingUseSeconds = 40f; // pending lease lifetime is 45 s; use it well inside that
    private string pendingUrlStr = "";          // URL of the request in flight; late callbacks are ignored
    // Wire form of the current stat / name item: payload + check bytes for this lease and commit_seq.
    private byte[] statWire;
    private string statWireHex = "";
    private string statWireKey = "";
    private string statWireSig = "";
    private int statS0 = 0;                     // commit_seq the check was built for
    private bool statDoneSent = false;
    private byte[] nameWire;
    private string nameWireHex = "";
    private string nameWireKey = "";
    private string nameWireSig = "";
    private int nameS0 = 0;
    private bool nameDoneSent = false;
    private string nameText = "";

    // Visit signal: one request per world join (a VRChat session in this world = one Start of this
    // behaviour; a rejoin or a new instance is a new session). Sent first, before PlayerData or the
    // scanner are ready, so a short stay is still recorded. Carries nothing but the URL itself: no
    // name, no specs, no avatar. The Worker identifies the sender only by its hashed IP, so two
    // accounts on one connection are one visitor, and it folds repeats from the same IP and world
    // within 120 s into one visit (that covers the retries below).
    private const int MaxVisitAttempts = 3;     // the first try plus two retries after a failure
    private bool visitDone = false;             // got an answer, gave up, or not configured
    private int visitAttempts = 0;

    // Avatar history (contract with the Worker, through the stat byte URLs and /stat[/{world}]/done):
    //   2 bytes  {hi}{lo}     entry avatar: linked to this connection's latest visit row of this world
    //                         that has no avatar yet (within 30 min)
    //   3 bytes  01 {hi}{lo}  avatar switch: one row in avatar_switch_events (the Worker folds the same
    //                         id from the same connection and world within 30 s)
    //   6/8 bytes             exact numbers only; the Worker no longer links these to visits, so a
    //                         record left over from an earlier session cannot tag this visit wrongly.
    // "Entry" is the first avatar of the session that finished measuring. If the player changed before
    // that, it is the later one; if that first avatar has no humanoid id, the visit gets no entry tag
    // at all and later avatars are sent as switches (never passed off as the entry avatar).
    // Tags go before any queued 8-byte record but never cut into one being sent.
    private bool visitRecorded = false;         // /visit got an answer: there is a row to link to
    private float visitReplyTime = -1000f;
    private bool visitSawEmptyStatDraft = false; // the /visit reply showed no stat draft in progress
    // Server state piggybacked on recent replies (/visit, /scan, /name/*), used to skip one status
    // request. Only trusted while fresh, only when it says "empty" or "the start of ours" (anything
    // else is judged by a real status request), and dropped the moment we send a stat request
    // ourselves. The per-byte echo check still catches anyone who wrote in between.
    private const float KnownDraftSeconds = 60f;
    private string knownStatDraft = "";
    private float knownStatDraftTime = -1000f;
    private DataDictionary visitReplyDict;      // for the confirmed names and name draft of /visit
    private bool visitNameDraftUsable = false;  // the name draft in visitReplyDict is still unused
    private bool statIsTag = false;             // the record in the stat stream is an avatar tag
    private const int MaxTagsPerSession = 20;   // quota guard against someone flicking through avatars
    private const int MaxQueuedTags = 4;
    private const float TagIdGraceSeconds = 20f; // how long a judged avatar may stay unreadable
    private const int SwitchTagFlag = 0x10000;  // in tagQueue: set = switch (3 bytes), clear = entry
    private const byte SwitchTagPrefix = 0x01;
    private int[] tagQueue = new int[0];        // waiting tags, oldest first: id | SwitchTagFlag
    private int tagsThisSession = 0;
    private int lastHistoryId = 0;              // newest id queued or sent: a repeat is not a change
    private int historySwap = -1;               // avatarSwapCount whose avatar was already handled
    private float historySwapSince = -1f;       // when that swap was first seen judged but unreadable
    private bool entryDecided = false;          // the session's first measured avatar was handled
    private const int VisitTagBytes = 2;
    // A foreign draft of tag length that has not moved for this long belongs to a client that left
    // mid-tag (a live sender writes every few seconds, and even a 96 s collision backoff is shorter);
    // it is cleared instead of waiting NameStaleSeconds.
    private const double StaleTagDraftSeconds = 120.0;
    private int pendingKind = KindData;

    // Name upload state.
    private const int NameNotStarted = 0;   // display name not read yet
    private const int NameNeedStatus = 1;   // must ask the server how far the draft is before sending
    private const int NameSending = 2;      // draft is a prefix of our name; send the next byte or done
    private const int NameWaiting = 3;      // someone else on this connection is sending a name; wait
    private const int NameNeedReset = 4;    // draft is wrong; clear it
    private const int NameConfirmed = 5;    // server has our name
    private const int NameStopped = 6;      // off, unsupported name, or gave up for this session
    private const int MaxNameBytes = 256;   // Worker refuses longer drafts
    private const int MaxNameResets = 3;    // per session, so two clients on one IP cannot loop forever
    private const int MaxNameFailures = 3;  // consecutive failed requests before giving up for the session
    // A foreign draft untouched this long is abandoned. Server drafts are per connection, not per
    // world: a draft left by this same player in ANOTHER world (its record lives in that world's
    // PlayerData, so here it looks foreign) used to block uploads for 10 minutes. A live sender's
    // longest silence without writing: a 96 s collision backoff, then a status request that times
    // out (30 s) plus the send gap (~8 s), twice; a third failure stops it (~172 s in all). 180 s
    // stays above that. A sender stalled even longer has its draft cleared: its next byte then no
    // longer matches its own prefix, so it backs off and starts over instead of finishing.
    private const float NameStaleSeconds = 180f;
    private const float NameRecheckSeconds = 60f;   // how often to look again while someone else sends
    // Random backoff after a collision (two clients on one connection wrote into the same draft at the
    // same moment). Each side waits a random slot, then asks for status before resetting. Slots are
    // wider than status -> reset -> first byte (~3 requests), so the earlier side has written a byte
    // by the time the later side looks, and the later side sees a fresh foreign draft and waits.
    private const float BackoffBaseSeconds = 6f;
    // One step costs up to ~8 s (6 s cooldown + 2 s loop + latency), so three steps need ~24 s.
    private const float BackoffSlotSeconds = 30f;
    private const int BackoffSlots = 4;             // waits of 6, 36, 66 or 96 s
    private const double BackoffAgeSlack = 2.0;     // server ages are whole seconds, measured from the write
    private const string NameShareKey = "pcNameShare_v1";         // int: 1 share, 0 don't
    private const string NameConfirmedKey = "pcNameConfirmed_v1"; // hex of the name the server confirmed
    private const string HexDigits = "0123456789abcdef";
    private int nameState = NameNotStarted;
    private byte[] nameBytes;
    private string nameHex = "";
    private int nameNext = 0;               // index of the next byte to send
    private float nameWaitUntil = 0f;
    private int nameResets = 0;
    private float nameBackoff = 0f;         // > 0 while waiting out a collision; the length of that wait
    private int nameFailures = 0;
    private bool nameShare = true;
    private bool nameShareLoaded = false;   // the player's own choice was found in PlayerData
    private bool stopAfterReset = false;    // the reset in flight was caused by switching names off
    private string confirmedHex = "";

    // Exact-numbers upload state. A pending record is kept in PlayerData until /stat/done confirms it,
    // so leaving mid-way resumes next session instead of losing the numbers.
    private const int StatIdle = 0;         // nothing to send
    private const int StatNeedStatus = 1;   // must learn where the server draft is
    private const int StatSending = 2;
    private const int StatWaiting = 3;      // someone else on this connection is sending a record
    private const int StatNeedReset = 4;
    private const int StatStopped = 5;      // gave up for this session
    private const int StatRecordBytes = 8;
    private const string StatPendingKey = "pcStatPending_v2";     // 8-byte records
    private const string StatPendingKeyV1 = "pcStatPending_v1";   // 6-byte records of older builds
    private const int StatRecordBytesV1 = 6;
    private int statState = StatIdle;
    private byte[] statRecord;
    private string statHex = "";
    private int statNext = 0;
    private float statWaitUntil = 0f;
    private int statResets = 0;
    private float statBackoff = 0f;         // > 0 while waiting out a collision; the length of that wait
    private int statFailures = 0;
    // A swap to another avatar while a record is still on its way queues the new record instead of
    // replacing the old one. avatarSwapCount tells "same avatar, heavier outfit" (replace) apart from
    // "different avatar" (queue). 8 records x 6 bytes = 48 bytes of PlayerData at most.
    private const int MaxQueuedStats = 8;
    // Backfill: avatars whose bucket was uploaded before v2 records existed (or by an older build) have
    // no exact numbers / avatar id on the server. Once worn in the outfit that matches their stored
    // bucket, only the 8-byte record is sent (no /scan, no name). The ids confirmed by /stat/done are
    // kept here so a backfill is never repeated. 2 bytes per id, newest last, at most 128 = 256 bytes.
    private const string ExactSentKey = "pcExactSentIds_v1";
    private const int MaxExactSentIds = 128;
    private byte[] exactSentIds = new byte[0];
    private int backfillSwap = -1;          // avatarSwapCount the backfill was last considered for
    private int avatarSwapCount = 0;
    private int statRecordSwap = -1;
    private byte[] statQueue = new byte[0];
    private int[] statQueueSwap = new int[0];
    // Event byte (9th byte) of a record: 0 none, EventEntry, EventSwitch. Held in memory for this
    // session only. PlayerData stores 8-byte records, so a record resumed in a later session is
    // always sent as 8 bytes and can never be recorded as an entry or switch of that later visit.
    private const int EventNone = 0;
    private const int EventEntry = 1;
    private const int EventSwitch = 2;
    private int statRecordEvent = EventNone;
    private int[] statQueueEvent = new int[0];
    private int pendingExactTri = 0;
    private float pendingExactVram = 0f;
    private int pendingExactMat = 0;
    private int pendingExactAvatarId = 0;
    private bool[] errorSent = new bool[ErrorCodeCount];    // one report per code per session
    private bool[] errorQueued = new bool[ErrorCodeCount];  // several codes can wait at once
    private bool urlsChecked = false;       // scene URL arrays checked once per session
    private int badJsonInARow = 0;          // consecutive unreadable name/stat replies
    private const int MaxBadJson = 3;       // that many in a row is not a one-off network hiccup
    private bool uploadErrorReported = false;       // first upload failure already logged once

    // Heaviest reading seen for the avatar the player is wearing now, and the bucket already reported
    // for it. All four reset only on a real avatar swap (OnAvatarChanged), never on an outfit toggle.
    private int peakTris = 0;
    private float peakVramMB = 0f;
    private int peakMats = 0;
    private bool peakReported = false;
    private int sentT = -1;
    private int sentV = -1;
    private int sentM = -1;
    private int pendingT = -1;
    private int pendingV = -1;
    private int pendingM = -1;

    // Body memory: avatars this player has worn before in this world, recognised by limb proportions,
    // each with the highest tiers already reported. Lets "A -> B -> back to A" pick up where A left off.
    // Record (v2) = 3 proportion bytes, eye byte, sentT, sentV, sentM, avatar id hi, lo = 9 bytes.
    // 64 records = 576 bytes of PlayerData. v1 records (6 bytes, no eye, no id) are migrated on restore
    // with eye 0 / id 0 = "not known yet": they match on limbs only and get an id the next time worn.
    private const string BodiesKey = "pcAvatarBodies_v2";
    private const string BodiesKeyV1 = "pcAvatarBodies_v1";
    private const int BodyRecordSize = 9;
    private const int BodyRecordSizeV1 = 6;
    private const int MaxBodies = 64;
    private const int BodyTolerance = 3;    // per proportion byte; one byte = 1/512, so about +-2 %
    // Eye byte = eye height / summed limb length x 160, clamped 1..255 (0 = unknown). Typical
    // humanoids land around 80-110, so one step is about 1 % and the tolerance about +-2 %.
    private const float EyeScale = 160f;
    private const int EyeTolerance = 2;
    // Avatar id: the four values are coarsened into bins before hashing, so tiny measuring noise
    // between worlds keeps the same id. Bins are wider than the in-world tolerance windows.
    private const int IdLimbBin = 6;        // proportion bytes per bin (~1.2 % of the limb total)
    private const int IdEyeBin = 4;         // eye bytes per bin (~2.5 % of a typical eye ratio)
    private byte[] bodies = new byte[0];
    private bool bodyResolved = false;      // looked up the current avatar since the last swap
    private bool bodyValid = false;         // current avatar has a usable humanoid skeleton
    private int bodyIndex = -1;             // record of the current avatar in `bodies`, -1 = none yet
    private byte bodyA = 0;
    private byte bodyB = 0;
    private byte bodyC = 0;
    private byte bodyEye = 0;
    private bool bodiesFullLogged = false;

    // Layer 1 state: one bit per bucket index, 294 bits = 37 bytes of the 100 KB PlayerData budget.
    // The key carries the tier layout version: bits recorded under an older layout point at
    // different value ranges, so they must be discarded rather than reused. Bump this whenever
    // TriBuckets/VramBuckets/MatBuckets or any threshold array changes.
    // v4 also drops the bit the loading-placeholder bug recorded for bucket 0-0-0, which would
    // otherwise suppress a genuine <=32k / <=40MB / <=4 avatar forever. This key is local to the
    // client and is not part of the contract with the Worker.
    private const string SentBucketsKey = "pcSentBuckets_v4";
    private const string EpochKey = "pcSentEpoch_v4";    // which dataEpoch the stored bitset belongs to
    private byte[] sentBits;
    private bool restored = false;      // PlayerData loads asynchronously; uploading before it is back
                                        // would re-send everything on every join
    private bool storageFull = false;

    private void Start()
    {
        joinTime = Time.time;
        SendCustomEventDelayedSeconds(nameof(_CheckLoop), checkInterval);
    }

    /// Fires for the local player once their real avatar has loaded (and on every later change).
    /// Until this happens the scanner is measuring VRChat's loading placeholder, which settles into a
    /// perfectly stable — and completely meaningless — reading of a few dozen triangles.
    public override void OnAvatarChanged(VRCPlayerApi player)
    {
        if (!Utilities.IsValid(player) || !player.isLocal) return;
        sawLocalAvatarLoad = true;

        // A genuinely different avatar: start a fresh high-water mark. This event does NOT fire for an
        // outfit toggle, which is exactly what makes it usable to tell the two apart.
        peakTris = 0;
        peakVramMB = 0f;
        peakMats = 0;
        peakReported = false;
        sentT = -1;
        sentV = -1;
        sentM = -1;
        // Which body this is gets worked out again once the new avatar has settled; if the player
        // wore it before, its earlier tiers come back from PlayerData at that point.
        bodyResolved = false;
        bodyValid = false;
        bodyIndex = -1;
        // The new avatar's loading placeholder must start its own clock, not inherit the old one.
        lowSince = -1f;
        unsettledSince = -1f;
        // Exact numbers queued from now on belong to a different avatar than any still being sent.
        avatarSwapCount++;
        if (debugLog)
            Debug.Log("[CloudflareStatsUploader] Avatar swapped; peak reset.");
    }

    public void _CheckLoop()
    {
        SendCustomEventDelayedSeconds(nameof(_CheckLoop), Mathf.Max(1f, checkInterval));

        if (!uploadEnabled) return;

        // Watchdog: recover if VRChat drops a queued request without invoking success/error callbacks.
        // Runs before the restore/avatar waits so the visit, which goes out during those waits, can
        // time out and be retried there too.
        if (requestInFlight)
        {
            if (Time.time - lastSendTime < RequestTimeoutSeconds) return;
            requestInFlight = false;
            // Only a data request carries an (avGen, avStatus) worth marking as attempted; doing it
            // for a timed-out error report would suppress the next real upload.
            if (pendingKind == KindData)
            {
                attemptedGen = pendingGen;
                attemptedStatus = pendingStatus;
            }
            else if (IsNameKind(pendingKind))
            {
                OnNameRequestFailed();
            }
            else if (IsStatKind(pendingKind))
            {
                OnStatRequestFailed();
            }
            else if (pendingKind == KindVisit)
            {
                OnVisitFailed();
            }
            else if (pendingKind == KindClaim)
            {
                // The claim may have reached the Worker: that lease stays pending and frees itself
                // after 45 s without a byte (no quarantine). Claim again on the next free slot.
                chWaitUntil = 0f;
            }
            pendingKind = KindData;
            if (debugLog)
                Debug.LogWarning("[CloudflareStatsUploader] Request timed out after " + RequestTimeoutSeconds + "s; unlocked.");
        }

        // Rate limited (429): nothing goes out until the pause is over.
        if (Time.time < rateLimitedUntil) return;

        // The visit goes first, before waiting for PlayerData or the real avatar.
        if (TrySendVisit()) return;

        float inWorld = Time.time - joinTime;

        // Wait for PlayerData: sending before the bitset is restored would re-upload every bucket
        // this player already sent, every time they rejoin. If OnPlayerRestored never arrives
        // (persistence unavailable), give up waiting rather than going silent for the whole session —
        // but keep persistSentBuckets on, so a restore that merely arrives late still takes effect.
        if (persistSentBuckets && !restored)
        {
            if (inWorld < RestoreWaitSeconds) return;
            if (!restoreTimedOut)
            {
                restoreTimedOut = true;
                // Start recording now so anything uploaded while we wait is kept, and gets merged
                // with the stored bitset if OnPlayerRestored turns up afterwards.
                if (sentBits == null) sentBits = new byte[(TotalUrls + 7) / 8];
                QueueError(ErrPersistenceUnavailable);
                if (debugLog)
                    Debug.LogWarning("[CloudflareStatsUploader] PlayerData not restored after " + RestoreWaitSeconds +
                                     "s in world; continuing with session-only dedup (D1 still de-duplicates). " +
                                     "A later OnPlayerRestored will still be picked up.");
            }
        }

        // Wait for the real avatar. VRChat's loading placeholder holds a constant low triangle count,
        // so the scanner legitimately marks it "settled" (avStatus == 1) and we would upload that.
        if (!sawLocalAvatarLoad)
        {
            if (inWorld < AvatarWaitSeconds) return;
            sawLocalAvatarLoad = true;   // never fired; trust the scanner from here on
            if (debugLog)
                Debug.LogWarning("[CloudflareStatsUploader] No local OnAvatarChanged within " + AvatarWaitSeconds +
                                 "s in world; proceeding with whatever the scanner reports.");
        }

        if (!urlsChecked) CheckSceneUrls();
        if (Time.time - lastSendTime < Mathf.Max(5.5f, minSendCooldown)) return;
        if (packedUrls == null || packedUrls.Length < TotalUrls)
        {
            // Nothing can be uploaded, but the missing URLs can still be reported.
            int broken = FirstQueuedError(ErrorCodeCount);
            if (broken != 0) SendError(broken);
            return;
        }

        AvatarVerifyPlayerSync av = FindLocalAvatarStats();

        // A queued error report goes out only on a free slot, and only while there is no real reading
        // to send: data always wins the 5 s channel.
        bool haveReading = av != null && av.avHas && (av.avStatus == 1 || (includeApprox && av.avStatus == 2));
        int err = FirstQueuedError(ErrorCodeCount);
        if (err != 0 && !haveReading)
        {
            SendError(err);
            return;
        }

        // Avatar data first; only when it has nothing to send does the idle channel go to the name.
        if (TrySendData(av, inWorld)) return;

        // Pipeline errors (#4+) ride on the first slot the bucket upload does not need.
        err = FirstQueuedPipelineError();
        if (err != 0)
        {
            SendError(err);
            return;
        }
        // Queue C: events of this visit (history tags, exact records carrying an entry/switch byte)
        // go before the name; the name goes before plain exact records (left over from an earlier
        // session, backfills without an event, avatars worn too briefly). Events are not kept
        // across sessions, while the name draft (server) and plain records (PlayerData) resume next
        // time, so this order loses the least when a player leaves early.
        // A record already part-way on the server is never cut: it finishes first.
        NoteAvatarForHistory(av);
        PromoteEventWork();
        bool namePending = NamePending();
        if (HasEventWork())
        {
            // Anti-starvation: the name has its own server draft, so one name request can slip in
            // between stat requests without disturbing them. Give it one turn every MaxEventStreak.
            if (namePending && eventStreak >= MaxEventStreak && TrySendName()) { eventStreak = 0; return; }
            if (statState == StatIdle) StartQueuedTag(false);
            if (TrySendStats()) { if (namePending) eventStreak++; return; }
        }
        if (TrySendName()) { eventStreak = 0; return; }
        if (statState == StatIdle) StartQueuedTag(false);
        TrySendStats();
    }

    /// Adds the current avatar to the visit history once its reading was judged by the bucket stage
    /// (av.avGen == attemptedGen). One entry per avatar swap; a swap whose avatar never settles (the
    /// player moved on quickly) adds nothing. Same id as the last entry = no change, nothing sent.
    private void NoteAvatarForHistory(AvatarVerifyPlayerSync av)
    {
        if (!visitDone) return;     // the visit row (if any) must exist before the entry tag
        if (!sendExactStats || !StatUrlsReady()) return;
        if (historySwap == avatarSwapCount) return;
        if (av == null || !av.avHas || av.avGen != attemptedGen) return;

        int id = CurrentAvatarId();
        if (id == 0)
        {
            // Skeleton not readable yet, or not a humanoid: give it a short grace, then skip it.
            if (historySwapSince < 0f) historySwapSince = Time.time;
            if (Time.time - historySwapSince < TagIdGraceSeconds) return;
            historySwap = avatarSwapCount;
            historySwapSince = -1f;
            entryDecided = true;    // the entry avatar has no id: no entry tag, later ones are switches
            if (debugLog) Debug.Log("[CloudflareStatsUploader] Avatar has no humanoid id; not added to the history.");
            return;
        }
        historySwap = avatarSwapCount;
        historySwapSince = -1f;

        // The first measured avatar of the session is the entry; it needs a visit row to link to.
        bool isEntry = !entryDecided;
        entryDecided = true;
        if (isEntry && !visitRecorded) { lastHistoryId = id; return; }  // no visit row: nothing to tag
        if (id == lastHistoryId) return;                                 // reloaded the same avatar
        if (tagsThisSession + tagQueue.Length >= MaxTagsPerSession) return;

        // A new avatar (or a backfill) of this swap already has an 8-byte record carrying its id:
        // put the event on it as a 9th byte instead of a separate tag (saves 3 requests).
        if (TryAttachEvent(isEntry ? EventEntry : EventSwitch, id))
        {
            tagsThisSession++;
            lastHistoryId = id;
            if (debugLog) Debug.Log("[CloudflareStatsUploader] Avatar id " + id + " " + (isEntry ? "entry" : "switch") +
                                    " rides on its exact-number record (9 bytes).");
            return;
        }

        int n = tagQueue.Length;
        int keep = n >= MaxQueuedTags ? MaxQueuedTags - 1 : n;      // full: drop the oldest waiting
        int[] q = new int[keep + 1];
        for (int i = 0; i < keep; i++) q[i] = tagQueue[n - keep + i];
        q[keep] = isEntry ? id : (id | SwitchTagFlag);
        tagQueue = q;
        lastHistoryId = id;
        if (debugLog) Debug.Log("[CloudflareStatsUploader] Avatar id " + id + " queued as " + (isEntry ? "entry" : "switch") + ".");
    }

    /// Puts the oldest waiting tag into the stat stream. `draftCleared` = the server draft is known to
    /// be empty (a /stat/done just went through), so the bytes can go out without a status request.
    private bool StartQueuedTag(bool draftCleared)
    {
        if (tagQueue.Length == 0) return false;
        int entry = tagQueue[0];
        int[] q = new int[tagQueue.Length - 1];
        for (int i = 0; i < q.Length; i++) q[i] = tagQueue[i + 1];
        tagQueue = q;

        bool isSwitch = (entry & SwitchTagFlag) != 0;
        int id = entry & 0xFFFF;
        tagsThisSession++;
        statIsTag = true;
        statRecordEvent = EventNone;
        if (isSwitch)
        {
            statRecord = new byte[3];
            statRecord[0] = SwitchTagPrefix;
            statRecord[1] = (byte)(id >> 8);
            statRecord[2] = (byte)(id & 0xFF);
        }
        else
        {
            statRecord = new byte[VisitTagBytes];
            statRecord[0] = (byte)(id >> 8);
            statRecord[1] = (byte)(id & 0xFF);
        }
        statHex = ToHex(statRecord);
        statRecordSwap = -1000;     // never equal to a live swap: a new record queues behind the tag
        statNext = 0;
        statResets = 0;
        statFailures = 0;
        statBackoff = 0f;
        // Right after a done, or soon after a /visit reply that showed no draft: send straight away
        // (3 requests). Otherwise ask first (4). The per-byte echo check catches anyone in between.
        // Contract v3: TrySendStats also skips the status request whenever chDraftEmpty holds.
        statDoneSent = false;
        statWireKey = "";
        statState = draftCleared ? StatSending : StatNeedStatus;
        if (debugLog) Debug.Log("[CloudflareStatsUploader] Sending avatar id " + id + (isSwitch ? " (switch)." : " (entry)."));
        return true;
    }

    /// True for a foreign draft that looks like an avatar tag (2-byte entry or 3-byte 01 switch).
    private bool IsTagDraft(string draft)
    {
        return draft.Length == VisitTagBytes * 2 || (draft.Length == 6 && draft.StartsWith("01"));
    }

    /// The server draft is the start of a record of ours that is being held or queued: it is our own
    /// leftover from an earlier session, not someone else's upload, so it may be cleared at once.
    private bool IsOwnLeftoverDraft(string draft)
    {
        // At least 2 bytes, so a stranger's 1-byte draft cannot match one of ours by chance (1/256).
        if (draft.Length < 4 || draft.Length % 2 != 0) return false;
        if (statRecord != null && !statIsTag)
        {
            byte[] r0 = new byte[StatRecordBytes];
            for (int k = 0; k < StatRecordBytes && k < statRecord.Length; k++) r0[k] = statRecord[k];
            if (MatchesOwnRecord(draft, ToHex(r0))) return true;
        }
        int n = statQueue.Length / StatRecordBytes;
        for (int i = 0; i < n; i++)
        {
            byte[] r = new byte[StatRecordBytes];
            for (int k = 0; k < StatRecordBytes; k++) r[k] = statQueue[i * StatRecordBytes + k];
            if (MatchesOwnRecord(draft, ToHex(r))) return true;
        }
        return false;
    }

    /// The draft is a start of the 8-byte record, or the whole record plus one event byte left by
    /// an earlier session (a resumed record is 8 bytes, so that 9-byte draft is never ours to finish).
    private bool MatchesOwnRecord(string draft, string rec16)
    {
        if (rec16.StartsWith(draft)) return true;
        return draft.Length == rec16.Length + 2 && draft.StartsWith(rec16);
    }


    /// Sends the avatar bucket if there is one to send. Returns true when a request went out.
    private bool TrySendData(AvatarVerifyPlayerSync av, float inWorld)
    {
        if (av == null || !av.avHas) return false;

        bool ready = av.avStatus == 1 || (includeApprox && av.avStatus == 2);
        if (!ready)
        {
            // avStatus 2 means the scanner gave up waiting for the numbers to hold still. With
            // includeApprox off that avatar is never uploaded, so say why rather than vanishing —
            // but only once it has stayed unsettled for a while, not during an ordinary reload.
            if (av.avStatus == 2)
            {
                if (unsettledSince < 0f) unsettledSince = Time.time;
                if (Time.time - unsettledSince > ErrorPersistSeconds) QueueError(ErrScanNeverSettled);
            }
            else
            {
                unsettledSince = -1f;   // a fresh measurement started
            }
            return false;
        }
        unsettledSince = -1f;

        // Reject readings that cannot come from a loaded avatar. VRChat's loading placeholder measured
        // 68 triangles with no material slots and no texture memory, which the scanner reported as a
        // settled reading and we uploaded as bucket 0-0-0.
        if (av.avTris < minTriangles || av.avMats < minMaterials)
        {
            // A low reading right after joining or swapping is just the loading placeholder. Only once
            // it has stayed low continuously for ErrorPersistSeconds is the avatar really uncheckable;
            // staying silent about that case is how the 0-0-0 uploads went unnoticed.
            if (lowSince < 0f) lowSince = Time.time;
            float lowFor = Time.time - lowSince;
            if (!unavailableReported && lowFor > ErrorPersistSeconds)
            {
                unavailableReported = true;
                Debug.LogError("[CloudflareStatsUploader] Cannot check this avatar: still reading " +
                               av.avTris + " triangles / " + av.avMats + " material slots after " +
                               Mathf.RoundToInt(lowFor) + "s. Nothing was uploaded. The avatar may be " +
                               "blocked by safety settings, shown as a fallback, or have no rendered mesh.");
                QueueError(ErrAvatarUnavailable);
            }
            else if (debugLog)
            {
                Debug.Log("[CloudflareStatsUploader] Ignoring a not-yet-loaded avatar (tris=" + av.avTris +
                          ", mats=" + av.avMats + "); waiting for the real one.");
            }
            return false;     // deliberately not marked as attempted: retry when the real numbers arrive
        }
        unavailableReported = false;    // a usable reading arrived; report again if it regresses
        lowSince = -1f;

        // Skip if we already attempted this exact (avGen, avStatus) pair.
        // Allows upgrading from approx (2) -> settled (1) on the same avGen, while preventing
        // infinite retries on error (e.g., when Allow Untrusted URLs is disabled).
        if (av.avGen == attemptedGen && av.avStatus == attemptedStatus) return false;

        float meshMB = av.avTris * meshBytesPerTriangle / (1024f * 1024f);
        float vramMB = av.avTexUniqueMB + meshMB;

        // A reading no real avatar can produce: negative counts, or a VRAM estimate that is NaN or
        // infinite (NaN is the only value not equal to itself). Never upload it; report it once.
        if (av.avTris < 0 || av.avMats < 0 || vramMB != vramMB || vramMB > 1e9f || vramMB < 0f)
        {
            attemptedGen = av.avGen;
            attemptedStatus = av.avStatus;
            Debug.LogError("[CloudflareStatsUploader] Impossible reading (tris=" + av.avTris + ", mats=" + av.avMats +
                           ", vram=" + vramMB + "); not uploaded.");
            QueueError(ErrUnexpected);
            return false;
        }

        int t, v, m;
        if (trackAvatarPeak)
        {
            // Toggling clothes on the same avatar restarts the measurement (AvatarVerifyScanner bumps its
            // generation when a settled reading stops holding still), so each outfit would otherwise
            // land in D1 as a separate avatar. Keep the heaviest numbers seen since the player last
            // actually swapped avatars and report those: one avatar, one record, at its worst case.
            if (av.avTris > peakTris) peakTris = av.avTris;
            if (vramMB > peakVramMB) peakVramMB = vramMB;
            if (av.avMats > peakMats) peakMats = av.avMats;

            t = BucketInt(peakTris, triThresholds);
            // VRAM is bucketed in whole MB, rounded exactly like the exact record (PackStats uses
            // RoundToInt): the row's range then always agrees with the exact MB stored for it, and
            // with the Worker's vramToBucket. 40.3 MB is recorded as 40 MB, so it is "<=40MB".
            v = BucketFloat(Mathf.Round(peakVramMB), vramThresholds);
            m = BucketInt(peakMats, matThresholds);

            // First settled reading after a swap: if this body was worn before in this world, carry
            // over what was already reported for it, so coming back in a lighter outfit adds nothing.
            if (rememberAvatarBodies && !bodyResolved) ResolveBody();

            // New to this world's PlayerData but already on the server from another world (the
            // /visit reply lists this connection's avatar ids): adopt it instead of sending /scan
            // and the whole exact record again. The visit history tag still goes out.
            if (rememberAvatarBodies && !peakReported && TryAdoptServerKnown(t, v, m))
            {
                attemptedGen = av.avGen;
                attemptedStatus = av.avStatus;
                return false;
            }

            // Already reported this avatar at or above every axis: an outfit change that only takes
            // geometry away must not add a second, lighter row.
            if (peakReported && t <= sentT && v <= sentV && m <= sentM)
            {
                attemptedGen = av.avGen;
                attemptedStatus = av.avStatus;
                TryBackfillExact(t, v, m);
                return false;
            }
        }
        else
        {
            t = BucketInt(av.avTris, triThresholds);
            v = BucketFloat(Mathf.Round(vramMB), vramThresholds);     // whole MB, as stored
            m = BucketInt(av.avMats, matThresholds);
        }

        int idx = (t * VramBuckets + v) * MatBuckets + m;

        if (idx < 0 || idx >= TotalUrls || idx >= packedUrls.Length)
        {
            attemptedGen = av.avGen;
            attemptedStatus = av.avStatus;
            QueueError(ErrUnexpected);
            return false;
        }

        // Layer 1 dedup: this bucket was already uploaded (this session, or any earlier session in this world)
        if (AlreadySent(idx))
        {
            attemptedGen = av.avGen;
            attemptedStatus = av.avStatus;
            if (trackAvatarPeak) TryBackfillExact(t, v, m);
            return false;
        }

        VRCUrl url = packedUrls[idx];
        if (url == null) return false;

        requestInFlight = true;
        pendingKind = KindData;
        pendingIndex = idx;
        pendingT = t;
        // The exact numbers behind this bucket, sent in the background once the bucket is confirmed.
        pendingExactTri = trackAvatarPeak ? peakTris : av.avTris;
        pendingExactVram = trackAvatarPeak ? peakVramMB : vramMB;
        pendingExactMat = trackAvatarPeak ? peakMats : av.avMats;
        pendingExactAvatarId = CurrentAvatarId();   // taken now: the reply may come after a swap
        pendingV = v;
        pendingM = m;
        pendingGen = av.avGen;
        pendingStatus = av.avStatus;
        lastSendTime = Time.time;

        if (debugLog)
            Debug.Log("[CloudflareStatsUploader] Uploading bucket " + t + "-" + v + "-" + m +
                      " (tris=" + av.avTris + ", vram=" + vramMB.ToString("0.0") + "MB, mats=" + av.avMats + ")");

        pendingUrlStr = url.Get();
        VRCStringDownloader.LoadUrl(url, (IUdonEventReceiver)this);
        return true;
    }

    /// A callback belongs to the request in flight only if its URL is that request's URL. After the
    /// watchdog gave up on a request, VRChat can still deliver it minutes later (seen in VRChat:
    /// 2-4 min); such a late reply must not be taken as the answer to whatever is pending now.
    private bool IsCurrentCallback(IVRCStringDownload result)
    {
        string u = (result != null && result.Url != null) ? result.Url.Get() : "";
        if (requestInFlight && u == pendingUrlStr) return true;
        if (debugLog) Debug.Log("[CloudflareStatsUploader] Ignored a late or foreign reply.");
        return false;
    }

    public override void OnStringLoadSuccess(IVRCStringDownload result)
    {
        if (!IsCurrentCallback(result)) return;
        requestInFlight = false;
        rateLimitStreak = 0;

        if (pendingKind == KindClaim)
        {
            pendingKind = KindData;
            HandleClaimReply(result.Result);
            return;
        }

        if (pendingKind == KindVisit)
        {
            pendingKind = KindData;
            // An answer means the request reached the Worker: done for this session, readable or not.
            // An unreadable answer still counts towards #7 like the name and stat replies.
            visitDone = true;
            DataDictionary vd = ParseDict(result.Result);
            CountJsonReply(vd != null);
            // A 2xx answer means the Worker has the row (recorded now or folded into one from the
            // last 120 s); either way there is a visit to link the avatar tag to.
            visitRecorded = vd != null && ReadBool(vd, "ok", true);
            visitReplyTime = Time.time;
            // Contract v3: the legacy per-connection drafts are no longer used, so none of the draft
            // hints of this reply apply; the channel claim attached to it does.
            visitSawEmptyStatDraft = false;
            visitReplyDict = vd;
            visitNameDraftUsable = false;
            if (vd != null && HasKey(vd, "known_avatar_ids")) ParseKnownAvatarIds(ReadString(vd, "known_avatar_ids"));
            if (vd != null) AdoptVisitClaim(vd);
            if (debugLog) Debug.Log("[CloudflareStatsUploader] Visit recorded: " + result.Result);
            return;
        }

        if (IsNameKind(pendingKind))
        {
            HandleNameReply(result.Result);
            return;
        }
        if (IsStatKind(pendingKind))
        {
            HandleStatReply(result.Result);
            return;
        }

        if (pendingKind == KindError)
        {
            // An error report must never touch the bucket bookkeeping.
            if (debugLog) Debug.Log("[CloudflareStatsUploader] Error report delivered: " + result.Result);
            return;
        }

        lastSentIndex = pendingIndex;
        attemptedGen = pendingGen;
        attemptedStatus = pendingStatus;
        MarkSent(pendingIndex);     // only on confirmed success, never on error or timeout
        uploadErrorReported = false;    // a later failure is worth reporting again

        // Remember how heavy this avatar was reported as, so a lighter outfit adds nothing.
        if (pendingT > sentT) sentT = pendingT;
        if (pendingV > sentV) sentV = pendingV;
        if (pendingM > sentM) sentM = pendingM;
        peakReported = true;

        // Remember this body and how heavy it was reported, for the next time it is worn.
        if (rememberAvatarBodies && bodyValid)
        {
            bodyIndex = MergeBody(bodyA, bodyB, bodyC, bodyEye, sentT, sentV, sentM, pendingExactAvatarId);
            SaveBodies();
        }

        // The bucket is in; queue the exact numbers behind it (sent through the channel).
        QueueExactStats(pendingExactTri, pendingExactVram, pendingExactMat, pendingExactAvatarId, null);

        if (debugLog)
            Debug.Log("[CloudflareStatsUploader] Uploaded OK: " + result.Result);
    }

    public override void OnStringLoadError(IVRCStringDownload result)
    {
        if (!IsCurrentCallback(result)) return;
        requestInFlight = false;

        if (pendingKind == KindClaim)
        {
            pendingKind = KindData;
            chWaitUntil = Time.time + ClaimRetryFallbackSeconds;
            if (result.ErrorCode == 429 && rateLimitStreak < MaxRateLimitStreak) HandleRateLimited();
            if (debugLog) Debug.LogWarning("[CloudflareStatsUploader] Channel claim failed (" + result.ErrorCode + ").");
            return;
        }

        // 429 = the Worker's rate limit (burst per IP, or an hourly cap). Many players behind one
        // connection can trigger it without anything being wrong, so it is a pause, not a failure:
        // everything waits, the request is asked/redone afterwards, nothing counts towards the
        // failure limits. A long run of 429s falls through to the normal failure handling below.
        if (result.ErrorCode == 429 && rateLimitStreak < MaxRateLimitStreak)
        {
            HandleRateLimited();
            return;
        }

        if (pendingKind == KindVisit)
        {
            OnVisitFailed();
            if (debugLog)
                Debug.LogWarning("[CloudflareStatsUploader] Visit request failed (" + result.ErrorCode + "): " + result.Error);
            return;
        }

        if (IsStatKind(pendingKind))
        {
            OnStatRequestFailed();
            if (debugLog)
                Debug.LogWarning("[CloudflareStatsUploader] Stat request failed (" + result.ErrorCode + "): " + result.Error);
            return;
        }

        if (IsNameKind(pendingKind))
        {
            OnNameRequestFailed();
            if (debugLog)
                Debug.LogWarning("[CloudflareStatsUploader] Name request failed (" + result.ErrorCode + "): " + result.Error);
            return;
        }

        if (pendingKind == KindError)
        {
            // The error report itself could not be delivered. That is the one failure we can never
            // report to the server: the transport it would use is the broken part.
            if (debugLog)
                Debug.LogWarning("[CloudflareStatsUploader] Error report could not be delivered (" +
                                 result.ErrorCode + "): " + result.Error);
            return;
        }

        // Mark this (avGen, avStatus) as attempted so we don't spam failed requests if Untrusted URLs is off.
        // Next avatar change (avGen increment) or status upgrade (approx -> settled) will try again.
        attemptedGen = pendingGen;
        attemptedStatus = pendingStatus;
        // Report the first failure even without debugLog: the usual cause is "Allow Untrusted URLs"
        // being off, and that player would otherwise never find out why nothing is recorded.
        if (!uploadErrorReported)
        {
            uploadErrorReported = true;
            Debug.LogError("[CloudflareStatsUploader] Upload failed (" + result.ErrorCode + "): " + result.Error +
                           ". Check that Allow Untrusted URLs is enabled in VRChat settings.");
        }
        else if (debugLog)
        {
            Debug.LogWarning("[CloudflareStatsUploader] Upload skipped/failed (" + result.ErrorCode + "): " + result.Error);
        }
    }

    // ---- visit signal ----------------------------------------------------------------------------

    /// Sends the one visit of this session when the channel is free. Returns true when it went out.
    private bool TrySendVisit()
    {
        if (visitDone) return false;
        if (!sendVisit || visitUrl == null)
        {
            visitDone = true;   // older scene without the URL, or switched off: skip quietly, no #7
            return false;
        }
        if (Time.time - lastSendTime < Mathf.Max(5.5f, minSendCooldown)) return false;

        visitAttempts++;
        requestInFlight = true;
        pendingKind = KindVisit;
        lastSendTime = Time.time;
        if (debugLog) Debug.Log("[CloudflareStatsUploader] Sending visit (attempt " + visitAttempts + ").");
        pendingUrlStr = visitUrl.Get();
        VRCStringDownloader.LoadUrl(visitUrl, (IUdonEventReceiver)this);
        return true;
    }

    /// No answer: it may or may not have arrived. Retry on the next free slot, at most
    /// MaxVisitAttempts in all; the Worker folds the repeats from one IP and world into one visit.
    // ---- rate limit (HTTP 429) -------------------------------------------------------------------
    private const int MaxRateLimitStreak = 8;   // consecutive 429s before treating them as failures
    private int rateLimitStreak = 0;
    private float rateLimitedUntil = -1f;

    private void HandleRateLimited()
    {
        rateLimitStreak++;
        // 15, 30 or 45 s: spread players on one connection apart instead of retrying together.
        float wait = 15f + 15f * UnityEngine.Random.Range(0, 3);
        rateLimitedUntil = Time.time + wait;
        int kind = pendingKind;
        pendingKind = KindData;

        if (kind == KindVisit)
        {
            if (visitAttempts > 0) visitAttempts--;     // not an attempt: the request was refused
        }
        else if (kind == KindClaim)
        {
            chWaitUntil = rateLimitedUntil;
        }
        else if (IsStatKind(kind))
        {
            // Refused before it was applied, but ask before resending anyway (never assume the draft).
            if (statState != StatIdle && statState != StatStopped) statState = StatNeedStatus;
        }
        else if (IsNameKind(kind))
        {
            if (nameState != NameNotStarted && nameState != NameConfirmed && nameState != NameStopped)
                nameState = NameNeedStatus;
        }
        // KindData: not marked as attempted, so the same reading is uploaded after the wait.
        // KindError: that report was already marked sent; it is not repeated.
        if (debugLog)
            Debug.LogWarning("[CloudflareStatsUploader] Rate limited by the server (429, " + rateLimitStreak +
                             " in a row); pausing all requests for " + wait + " s.");
    }

    private void OnVisitFailed()
    {
        pendingKind = KindData;
        if (visitAttempts >= MaxVisitAttempts) visitDone = true;
    }

    // ---- error reporting -------------------------------------------------------------------------

    /// Queues one error code. Reports are capped at one per code per session: a client that cannot
    /// measure itself would otherwise keep saying so every few seconds for as long as it stays.
    private void QueueError(int code)
    {
        if (!reportErrors) return;
        if (code < 1 || code > ErrorCodeCount) return;
        if (errorUrls == null || errorUrls.Length < code) return;
        if (errorSent[code - 1] || errorQueued[code - 1]) return;
        errorQueued[code - 1] = true;
    }

    /// #7 for a scene whose URL arrays are not what the Editor menu generates. Only switched-on parts
    /// count: a world that turned names off on purpose has no name URLs and that is fine.
    private void CheckSceneUrls()
    {
        urlsChecked = true;
        bool ok = packedUrls != null && packedUrls.Length >= TotalUrls;
        if ((sendPlayerName || sendExactStats) && !ChannelUrlsReady()) ok = false;
        if (ok) return;
        Debug.LogError("[CloudflareStatsUploader] Scene URLs are incomplete (bucket, name or stat URL arrays " +
                       "missing or short). Run Tools > Polygon Checker > Cloudflare setup again.");
        QueueError(ErrUnexpected);
    }

    /// #7 after several unreadable name/stat replies in a row (a captive portal or proxy page instead
    /// of JSON, or a broken Worker deploy). A single bad reply is just retried as before.
    private void CountJsonReply(bool readable)
    {
        if (readable) { badJsonInARow = 0; return; }
        badJsonInARow++;
        if (badJsonInARow < MaxBadJson) return;
        QueueError(ErrUnexpected);
        // Every unreadable reply leads to another status request, so without this the name and stat
        // streams would keep asking every few seconds for the whole session. Their pending data stays
        // in PlayerData / on the server and resumes next session.
        if (nameState != NameConfirmed && nameState != NameStopped) nameState = NameStopped;
        if (statState != StatIdle && statState != StatStopped) statState = StatStopped;
        Debug.LogWarning("[CloudflareStatsUploader] " + badJsonInARow + " unreadable server replies in a row; " +
                         "name and exact-number uploads paused for this session.");
    }

    /// Lowest queued code up to `upTo`, or 0.
    private int FirstQueuedError(int upTo)
    {
        for (int c = 1; c <= upTo && c <= ErrorCodeCount; c++)
            if (errorQueued[c - 1]) return c;
        return 0;
    }

    private int FirstQueuedPipelineError()
    {
        for (int c = LastScannerErrorCode + 1; c <= ErrorCodeCount; c++)
            if (errorQueued[c - 1]) return c;
        return 0;
    }

    private void SendError(int code)
    {
        errorQueued[code - 1] = false;
        VRCUrl url = errorUrls[code - 1];
        if (url == null) return;

        // Marked as sent before the result comes back, on purpose: a failed error report must not be
        // retried, or a client with no working connection would retry it for the whole session.
        errorSent[code - 1] = true;

        requestInFlight = true;
        pendingKind = KindError;
        lastSendTime = Time.time;

        if (debugLog)
            Debug.Log("[CloudflareStatsUploader] Reporting error code " + code + " to the server.");

        pendingUrlStr = url.Get();
        VRCStringDownloader.LoadUrl(url, (IUdonEventReceiver)this);
    }

    // ---- player name ---------------------------------------------------------------------------

    /// Called only when the avatar data had nothing to send, so the name never delays real data.
    /// Returns true when a request went out, so the exact numbers only get a slot the name left free.
    private bool TrySendName()
    {
        // A reset caused by switching names off must still go out, to clear the partial draft.
        if (nameState == NameNeedReset && stopAfterReset)
        {
            if (chIndex < 0 || !ChannelUrlsReady()) { stopAfterReset = false; nameState = NameStopped; return false; }
            SendNameRequest(chResetUrls[chIndex], KindNameReset);
            return true;
        }

        if (!sendPlayerName || !NameShareOn()) return false;
        if (nameState == NameConfirmed || nameState == NameStopped) return false;
        if (!ChannelUrlsReady()) return false;

        if (nameState == NameNotStarted && !PrepareName()) return false;
        // One item at a time on the channel: never touch it while a stat item has bytes on it.
        if (StatHoldsChannel()) return false;

        if (nameState == NameWaiting)
        {
            if (Time.time < nameWaitUntil) return false;
            nameState = NameNeedStatus;
        }

        DropStalePendingLease();
        if (chIndex < 0) return TryClaimChannel();
        if (nameState == NameNeedStatus && chDraftEmpty) { nameNext = 0; nameState = NameSending; }
        if (!EnsureNameWire()) return false;

        if (nameState == NameNeedStatus)
        {
            SendNameRequest(chStatusUrls[chIndex], KindNameStatus);
            return true;
        }
        if (nameState == NameNeedReset)
        {
            SendNameRequest(chResetUrls[chIndex], KindNameReset);
            return true;
        }
        if (nameState == NameSending)
        {
            if (nameNext < nameWire.Length)
            {
                chDraftEmpty = false;
                SendNameRequest(chByteUrls[chIndex * 256 + (int)nameWire[nameNext]], KindNameByte);
            }
            else
            {
                nameDoneSent = true;
                SendNameRequest(chDoneNameUrls[chIndex], KindNameDone);     // only after the echo matched
            }
            return true;
        }
        return false;
    }

    /// Reads the display name once. Returns false when there is nothing to send.
    private bool PrepareName()
    {
        VRCPlayerApi local = Networking.LocalPlayer;
        if (!Utilities.IsValid(local)) return false;
        string n = local.displayName;
        if (string.IsNullOrEmpty(n)) return false;      // not available yet; try again next loop

        byte[] b = System.Text.Encoding.UTF8.GetBytes(n);
        if (b.Length == 0 || b.Length > MaxNameBytes)
        {
            nameState = NameStopped;
            if (debugLog) Debug.LogWarning("[CloudflareStatsUploader] Name is " + b.Length + " bytes; not sending it.");
            return false;
        }

        // nameBytes / nameHex stay the UTF-8 identity of the name (PlayerData and names_hex compare on
        // it, as before); what goes on the wire may be the shorter Thai packing (see NameWirePayload).
        nameBytes = b;
        nameHex = ToHex(b);
        nameText = n;
        nameNext = 0;
        nameWireKey = "";
        nameDoneSent = false;
        byte[] probe = NameWirePayload();
        if (probe.Length + CheckBytes > MaxWireBytes)
        {
            nameState = NameStopped;
            if (debugLog) Debug.LogWarning("[CloudflareStatsUploader] Name is " + probe.Length + " bytes on the wire; not sending it.");
            return false;
        }

        // Already confirmed in an earlier session with this exact name: no request at all.
        // A different name (the player renamed) falls through and is sent as a new name.
        if (confirmedHex == nameHex)
        {
            nameState = NameConfirmed;
            if (debugLog) Debug.Log("[CloudflareStatsUploader] Name already on the server.");
            return false;
        }

        // P1: the /visit reply already lists this connection's confirmed names and its name draft.
        if (visitReplyDict != null)
        {
            // A confirmed name does not go stale, so the list is good whenever it arrived. The match
            // is on the exact UTF-8 bytes of our own name, so another person's name on a shared
            // connection never confirms ours.
            if (NamesContain(visitReplyDict, nameHex))
            {
                MarkNameConfirmed();
                if (debugLog) Debug.Log("[CloudflareStatsUploader] Name already on the server (from the visit reply).");
                return false;
            }
        }

        // Never assume where the draft is: ask first, unless the channel draft is known to be empty
        // (just claimed, or right after a commit), which TrySendName checks.
        nameState = NameNeedStatus;
        return true;
    }

    private void SendNameRequest(VRCUrl url, int kind)
    {
        if (url == null) { nameState = NameStopped; return; }
        requestInFlight = true;
        pendingKind = kind;
        lastSendTime = Time.time;
        pendingUrlStr = url.Get();
        VRCStringDownloader.LoadUrl(url, (IUdonEventReceiver)this);
    }

    /// Every name route replies with what the server holds, so each reply is checked against the real
    /// name before anything else is sent. Nothing is confirmed unless it matched exactly.
    private void HandleNameReply(string json)
    {
        int kind = pendingKind;
        pendingKind = KindData;
        nameFailures = 0;

        if (stopAfterReset && kind == KindNameReset)
        {
            stopAfterReset = false;
            nameState = NameStopped;
            if (debugLog) Debug.Log("[CloudflareStatsUploader] Name sharing off; partial name cleared.");
            return;
        }

        DataDictionary d = ParseDict(json);
        if (d == null)
        {
            nameState = NameNeedStatus;
            CountJsonReply(false);      // after the state: it may stop the upload
            return;
        }
        CountJsonReply(true);

        // A done whose reply was lost, then asked about: commit_seq moved on by one and the last
        // commit is exactly our name -> it went in. Checked before the lease checks, because an
        // expired lease still reports its own last commit.
        if (kind == KindNameStatus && nameDoneSent && CommitIsOurs(d, nameS0, nameWireSig))
        {
            NoteCommit(d);
            MarkNameConfirmed();
            return;
        }
        if (!ChannelPreamble(d, kind, true)) return;

        if (kind == KindNameDone)
        {
            if (ReadBool(d, "ok", false) && !ReadBool(d, "noop", false))
            {
                NoteCommit(d);
                MarkNameConfirmed();
            }
            else nameState = NameNeedStatus;    // noop: decide from commit_seq / last_sig
            return;
        }

        if (kind == KindNameReset)
        {
            chDraftEmpty = true;
            nameNext = 0;
            nameDoneSent = false;
            nameState = NameSending;    // the draft is empty now
            return;
        }

        string draft = ReadString(d, "draft_hex");
        chDraftEmpty = draft.Length == 0;
        if (!EnsureNameWire()) return;

        // The channel is ours, so the draft is the start of our name (empty counts) or something
        // left over (a late byte of an earlier lease): carry on, or clear it.
        if (draft.Length % 2 == 0 && draft.Length <= nameWireHex.Length && nameWireHex.StartsWith(draft))
        {
            nameNext = draft.Length / 2;
            nameState = NameSending;
            if (debugLog && kind == KindNameStatus)
                Debug.Log("[CloudflareStatsUploader] Name resumes at byte " + nameNext + "/" + nameWire.Length + ".");
            return;
        }
        if (debugLog) Debug.Log("[CloudflareStatsUploader] Channel draft is not our name; clearing it.");
        CountReset(NameNeedReset);
    }

    // ---- collision handling shared by name and exact numbers --------------------------------------
    private const int ForeignWait = 0;      // someone else is sending right now: let them finish
    private const int ForeignBackoff = 1;   // we just collided: wait a random slot, then look again
    private const int ForeignReset = 2;     // nobody owns the draft: clear it

    /// What to do when the server draft is not the start of ours.
    ///  - Right after our own byte: we collided (or a byte doubled). Never reset straight away; both
    ///    sides would reset and collide again. Back off a random time instead.
    ///  - Status check after that backoff: if nobody wrote during our wait (draft at least as old as
    ///    the wait), the mixed draft is abandoned and we clear it. If it changed while we waited, the
    ///    other side won the draw and is sending, so we wait for it rather than reset its work.
    ///  - Any other status check: someone else is sending; wait, unless the draft is long abandoned.
    private int NextAfterForeignDraft(bool afterOwnByte, double age, float backoff)
    {
        if (age >= NameStaleSeconds) return ForeignReset;
        if (afterOwnByte) return ForeignBackoff;
        if (backoff > 0f && age + BackoffAgeSlack >= backoff) return ForeignReset;
        return ForeignWait;
    }

    private float RandomBackoff()
    {
        return BackoffBaseSeconds + BackoffSlotSeconds * UnityEngine.Random.Range(0, BackoffSlots);
    }

    private void CountReset(int nextState)
    {
        nameResets++;
        if (nameResets > MaxNameResets)
        {
            nameState = NameStopped;
            QueueError(ErrNameUploadStopped);
            Debug.LogWarning("[CloudflareStatsUploader] Name upload kept getting mixed up (shared connection?); " +
                             "giving up for this session. It will resume next time.");
            return;
        }
        nameState = nextState;
    }

    /// A name request got no answer: it may or may not have reached the server, so ask before sending
    /// anything else. Repeated failures (e.g. untrusted URLs blocked) stop the name for this session.
    private void OnNameRequestFailed()
    {
        pendingKind = KindData;
        if (stopAfterReset) { stopAfterReset = false; nameState = NameStopped; return; }
        nameFailures++;
        if (nameFailures >= MaxNameFailures)
        {
            nameState = NameStopped;
            QueueError(ErrNameUploadStopped);
            if (debugLog) Debug.LogWarning("[CloudflareStatsUploader] Name requests keep failing; stopped for this session.");
            return;
        }
        if (nameState != NameNotStarted && nameState != NameConfirmed) nameState = NameNeedStatus;
    }

    private void MarkNameConfirmed()
    {
        nameState = NameConfirmed;
        nameNext = 0;
        nameDoneSent = false;
        nameWireKey = "";
        nameBackoff = 0f;
        confirmedHex = nameHex;
        if (persistSentBuckets && !storageFull) PlayerData.SetString(NameConfirmedKey, nameHex);
        if (debugLog) Debug.Log("[CloudflareStatsUploader] Name confirmed on the server.");
    }

    private bool NameShareOn()
    {
        // Names go out automatically; there is no in-world button. The per-player choice below only
        // exists so a toggle can be added back later without touching this logic.
        return nameShareLoaded ? nameShare : true;
    }

    /// For an in-world toggle: switches sending the player's name on or off and remembers the choice.
    /// Switching off mid-way also clears the partial name from the server. A name that was already
    /// confirmed stays on the server; removing it needs a server-side delete.
    public void ToggleNameSharing()
    {
        nameShare = !NameShareOn();
        nameShareLoaded = true;
        if (persistSentBuckets && !storageFull) PlayerData.SetInt(NameShareKey, nameShare ? 1 : 0);

        if (!nameShare)
        {
            if ((nameState == NameSending && nameNext > 0) || nameState == NameNeedReset)
            {
                stopAfterReset = true;
                nameState = NameNeedReset;
            }
            else if (nameState != NameConfirmed)
            {
                nameState = NameStopped;
            }
        }
        else if (nameState == NameStopped)
        {
            nameState = NameNotStarted;
            nameResets = 0;
            nameFailures = 0;
        }
    }

    public bool IsNameSharingOn()
    {
        return NameShareOn();
    }

    /// Short state for an in-world label next to the toggle.
    public string NameStatusText()
    {
        if (!sendPlayerName) return "off";
        if (!NameShareOn()) return "not shared";
        if (nameState == NameConfirmed) return "sent";
        if (nameState == NameSending && nameWire != null) return "sending " + nameNext + "/" + nameWire.Length;
        if (nameState == NameSending && nameBytes != null) return "sending";
        if (nameState == NameWaiting) return "waiting";
        if (nameState == NameStopped) return "paused";
        return "starting";
    }

    private bool NameUrlsReady()
    {
        return ChannelUrlsReady();      // contract v3: the name goes through the channel URLs
    }

    private string ToHex(byte[] b)
    {
        string s = "";
        for (int i = 0; i < b.Length; i++)
        {
            int x = b[i];
            s += HexDigits.Substring(x >> 4, 1) + HexDigits.Substring(x & 15, 1);
        }
        return s;
    }

    private string ReadString(DataDictionary d, string key)
    {
        DataToken v;
        if (d.TryGetValue(key, out v) && v.TokenType == TokenType.String) return v.String;
        return "";
    }

    private double ReadNumber(DataDictionary d, string key, double fallback)
    {
        DataToken v;
        if (!d.TryGetValue(key, out v)) return fallback;
        // The Worker sends whole seconds; accept any numeric token rather than assume how it parses.
        TokenType t = v.TokenType;
        if (t == TokenType.Double || t == TokenType.Float || t == TokenType.Int || t == TokenType.Long)
            return v.Number;
        return fallback;
    }

    private bool ReadBool(DataDictionary d, string key, bool fallback)
    {
        DataToken v;
        if (d.TryGetValue(key, out v) && v.TokenType == TokenType.Boolean) return v.Boolean;
        return fallback;
    }

    private bool NamesContain(DataDictionary d, string hex)
    {
        if (string.IsNullOrEmpty(hex)) return false;
        DataToken v;
        if (!d.TryGetValue("names_hex", out v) || v.TokenType != TokenType.DataList) return false;
        DataList list = v.DataList;
        for (int i = 0; i < list.Count; i++)
        {
            DataToken e = list[i];
            if (e.TokenType == TokenType.String && e.String == hex) return true;
        }
        return false;
    }

    // ---- exact numbers -------------------------------------------------------------------------

    private bool IsNameKind(int k)
    {
        return k >= KindNameStatus && k <= KindNameReset;
    }

    private bool IsStatKind(int k)
    {
        return k >= KindStatStatus && k <= KindStatReset;
    }

    /// Called where the bucket upload decided there is nothing new to send. Sends only the exact v2
    /// record for an avatar that was worn before but never got one. Conditions, all required:
    ///  - the body is in the body memory (so its reported tiers are known) and has a skeleton id;
    ///  - the current peak sits in exactly the stored tiers: the Worker replaces the id-less row of
    ///    that same bucket, so a lighter outfit would leave the old row next to the new one; such a
    ///    player is simply backfilled later, when the matching outfit is worn;
    ///  - the id has not been confirmed before; at most one try per avatar swap.
    private void TryBackfillExact(int t, int v, int m)
    {
        if (!sendExactStats || !rememberAvatarBodies || !StatUrlsReady()) return;
        if (backfillSwap == avatarSwapCount) return;
        if (bodyIndex < 0) return;
        int r = bodyIndex * BodyRecordSize;
        if (t != bodies[r + 4] || v != bodies[r + 5] || m != bodies[r + 6]) return;   // not that outfit yet

        int id = CurrentAvatarId();
        if (id == 0) return;
        backfillSwap = avatarSwapCount;
        if (ExactSent(id)) return;

        // A migrated v1 body gets its eye byte and id now, so this world keeps the id from here on.
        bool changed = false;
        if (bodies[r + 3] == 0 && bodyEye != 0) { bodies[r + 3] = bodyEye; changed = true; }
        if (bodies[r + 7] == 0 && bodies[r + 8] == 0)
        {
            bodies[r + 7] = (byte)(id >> 8);
            bodies[r + 8] = (byte)(id & 0xFF);
            changed = true;
        }
        if (changed) SaveBodies();

        if (debugLog) Debug.Log("[CloudflareStatsUploader] Backfilling exact numbers for avatar id " + id + ".");
        QueueExactStats(peakTris, peakVramMB, peakMats, id, null);     // no /scan reply: asks /stat/status
    }

    private bool ExactSent(int id)
    {
        for (int i = 0; i + 1 < exactSentIds.Length; i += 2)
            if ((((int)exactSentIds[i] << 8) | (int)exactSentIds[i + 1]) == id) return true;
        return false;
    }

    private void AddExactSent(int id)
    {
        if (id == 0 || ExactSent(id)) return;
        int n = exactSentIds.Length / 2;
        int keep = n >= MaxExactSentIds ? MaxExactSentIds - 1 : n;      // full: drop the oldest
        byte[] grown = new byte[(keep + 1) * 2];
        int from = (n - keep) * 2;
        for (int k = 0; k < keep * 2; k++) grown[k] = exactSentIds[from + k];
        grown[keep * 2] = (byte)(id >> 8);
        grown[keep * 2 + 1] = (byte)(id & 0xFF);
        exactSentIds = grown;
        if (persistSentBuckets && !storageFull) PlayerData.SetBytes(ExactSentKey, exactSentIds);
    }

    /// The agreed 8-byte v2 record (see the contract above the stat URL fields).
    private byte[] PackStats(int tri, float vramMB, int mat, int avatarId)
    {
        if (avatarId < 0 || avatarId > 0xFFFF) avatarId = 0;
        if (tri < 0) tri = 0;
        if (tri > 16777215) tri = 16777215;
        int vram = Mathf.RoundToInt(vramMB);
        if (vram < 0) vram = 0;
        if (vram > 4095) vram = 4095;
        if (mat < 0) mat = 0;
        if (mat > 4095) mat = 4095;

        byte[] r = new byte[StatRecordBytes];
        r[0] = (byte)((tri >> 16) & 0xFF);
        r[1] = (byte)((tri >> 8) & 0xFF);
        r[2] = (byte)(tri & 0xFF);
        r[3] = (byte)((vram >> 4) & 0xFF);
        r[4] = (byte)(((vram & 0x0F) << 4) | ((mat >> 8) & 0x0F));
        r[5] = (byte)(mat & 0xFF);
        r[6] = (byte)((avatarId >> 8) & 0xFF);
        r[7] = (byte)(avatarId & 0xFF);
        return r;
    }

    /// Called when a bucket upload is confirmed. Starts sending the exact numbers behind it, and uses
    /// the stat draft state attached to that /scan reply so no status request is needed.
    private void QueueExactStats(int tri, float vramMB, int mat, int avatarId, string scanReply)
    {
        if (!sendExactStats || !StatUrlsReady()) return;

        byte[] rec = PackStats(tri, vramMB, mat, avatarId);
        string hex = ToHex(rec);
        // Already going (statHex may carry an event byte after these 8 bytes).
        if (!statIsTag && statHex.Length >= hex.Length && statHex.StartsWith(hex) &&
            statState != StatIdle && statState != StatStopped) return;

        // Still sending the record of a DIFFERENT avatar (the player swapped mid-way): line this one up
        // behind it instead of throwing the earlier avatar's numbers away.
        if (statRecord != null && statRecordSwap != avatarSwapCount)
        {
            EnqueueStat(rec, avatarSwapCount);
            SaveStatPending();
            if (debugLog) Debug.Log("[CloudflareStatsUploader] Exact numbers queued behind the previous avatar's.");
            return;
        }

        // Same avatar, heavier outfit: the new numbers supersede the old ones, and any partial draft
        // of the old record is ours to clear.
        // A visit tag still in the stream is replaced too: this record links the visit by itself.
        bool ownPartial = statState == StatSending && statNext > 0;

        // A heavier outfit of the same avatar keeps the event already attached to the record it
        // replaces (that event has not reached the server yet). An idle stream starts without one.
        int keepEvent = (statRecord != null && !statIsTag && statRecordSwap == avatarSwapCount) ? statRecordEvent : EventNone;
        statIsTag = false;
        statRecordEvent = keepEvent;
        rec = WithEvent(rec, keepEvent);
        hex = ToHex(rec);
        statRecord = rec;
        statHex = hex;
        statRecordSwap = avatarSwapCount;
        statNext = 0;
        statResets = 0;
        statFailures = 0;
        SaveStatPending();

        if (ownPartial)
        {
            statState = StatNeedReset;
            return;
        }

        // Mid-way through a collision backoff: keep waiting it out. Judging the draft now, before the
        // wait is over, would mistake our own collision for someone else's fresh upload.
        if (statState == StatWaiting && statBackoff > 0f) return;

        // Contract v3: where the channel draft stands is known from the channel itself (chDraftEmpty
        // or a status request), never from the legacy draft fields of a /scan reply.
        statState = StatNeedStatus;
    }

    /// Runs only when neither the bucket nor the name needed the slot.
    private bool TrySendStats()
    {
        if (!sendExactStats) return false;
        if (statState == StatIdle || statState == StatStopped) return false;
        if (!ChannelUrlsReady() || statRecord == null) return false;
        // One item at a time on the channel: never touch it while the name has bytes on it.
        if (NameHoldsChannel()) return false;

        if (statState == StatWaiting)
        {
            if (Time.time < statWaitUntil) return false;
            statState = StatNeedStatus;
        }

        DropStalePendingLease();
        if (chIndex < 0) return TryClaimChannel();
        if (statState == StatNeedStatus && chDraftEmpty) { statNext = 0; statState = StatSending; }
        EnsureStatWire();

        if (statState == StatNeedStatus)
        {
            SendStatRequest(chStatusUrls[chIndex], KindStatStatus);
            return true;
        }
        if (statState == StatNeedReset)
        {
            SendStatRequest(chResetUrls[chIndex], KindStatReset);
            return true;
        }
        if (statState == StatSending)
        {
            if (statNext < statWire.Length)     // payload (8 record / 2-3 tag) + 2 check bytes
            {
                chDraftEmpty = false;
                SendStatRequest(chByteUrls[chIndex * 256 + (int)statWire[statNext]], KindStatByte);
            }
            else
            {
                statDoneSent = true;
                SendStatRequest(chDoneStatUrls[chIndex], KindStatDone);     // only after the echo matched
            }
            return true;
        }
        return false;
    }

    /// Remembers the stat draft a piggybacking reply reported, with the time it was seen.
    private void NoteKnownStatDraft(DataDictionary d)
    {
        // Contract v3: the stat_draft_hex some legacy routes still report is the old per-connection
        // draft, not our channel's. Never use it.
        knownStatDraft = "";
        knownStatDraftTime = -1000f;
    }

    /// Uses the remembered draft instead of a status request when it is fresh and is empty or the
    /// start of the current record. Anything else (a foreign or unknown draft) needs a real status,
    /// so the wait / backoff / reset rules always run on live data.
    private bool TryUseKnownStatDraft()
    {
        return false;   // contract v3: replaced by chDraftEmpty (see TrySendStats)
    }

    private bool TryUseKnownStatDraftLegacy()
    {
        if (statRecord == null || Time.time - knownStatDraftTime > KnownDraftSeconds) return false;
        string draft = knownStatDraft;
        if (draft.Length % 2 != 0 || draft.Length > statHex.Length || !statHex.StartsWith(draft)) return false;
        statNext = draft.Length / 2;
        statBackoff = 0f;
        statState = StatSending;
        knownStatDraftTime = -1000f;    // single use: our next byte changes the draft
        if (debugLog) Debug.Log("[CloudflareStatsUploader] Stat draft known from a recent reply; no status request.");
        return true;
    }

    private void SendStatRequest(VRCUrl url, int kind)
    {
        if (url == null) { statState = StatStopped; return; }
        knownStatDraftTime = -1000f;    // we are about to change or re-read the draft ourselves
        requestInFlight = true;
        pendingKind = kind;
        lastSendTime = Time.time;
        pendingUrlStr = url.Get();
        VRCStringDownloader.LoadUrl(url, (IUdonEventReceiver)this);
    }

    private void HandleStatReply(string json)
    {
        int kind = pendingKind;
        pendingKind = KindData;
        statFailures = 0;

        DataDictionary d = ParseDict(json);
        if (d == null)
        {
            statState = StatNeedStatus;
            CountJsonReply(false);      // after the state: it may stop the upload
            return;
        }
        CountJsonReply(true);

        // R2: a done whose reply was lost (or came back noop) is decided from commit_seq + last_sig,
        // never by sending the record again. Checked before the lease checks: an expired lease still
        // reports its own last commit.
        if (kind == KindStatStatus && statDoneSent && CommitIsOurs(d, statS0, statWireSig))
        {
            NoteCommit(d);
            MarkStatConfirmed();
            return;
        }
        if (!ChannelPreamble(d, kind, false)) return;

        if (kind == KindStatDone)
        {
            if (ReadBool(d, "ok", false) && !ReadBool(d, "noop", false))
            {
                NoteCommit(d);
                MarkStatConfirmed();
            }
            else statState = StatNeedStatus;    // noop: decide from commit_seq / last_sig
            return;
        }

        if (kind == KindStatReset)
        {
            chDraftEmpty = true;
            statNext = 0;
            statDoneSent = false;
            statBackoff = 0f;
            statState = StatSending;    // the draft is empty now
            return;
        }

        ApplyStatDraft(d, kind);
    }

    /// The channel is ours, so the draft is the start of our item (empty counts) or something left
    /// over (a late byte of an earlier lease): carry on, or clear it. No waiting or backoff: nobody
    /// else writes into this channel while our lease holds.
    private void ApplyStatDraft(DataDictionary d, int kind)
    {
        string draft = ReadString(d, "draft_hex");
        chDraftEmpty = draft.Length == 0;
        EnsureStatWire();
        if (draft.Length % 2 == 0 && draft.Length <= statWireHex.Length && statWireHex.StartsWith(draft))
        {
            statNext = draft.Length / 2;
            statBackoff = 0f;
            statState = StatSending;
            return;
        }
        if (debugLog) Debug.Log("[CloudflareStatsUploader] Channel draft is not our item; clearing it.");
        statBackoff = 0f;
        CountStatReset(StatNeedReset);
    }

    private void CountStatReset(int nextState)
    {
        statResets++;
        if (statResets > MaxNameResets)
        {
            statState = StatStopped;
            QueueError(ErrStatUploadStopped);
            Debug.LogWarning("[CloudflareStatsUploader] Exact-number upload kept getting mixed up (shared connection?); " +
                             "giving up for this session. It will resume next time.");
            return;
        }
        statState = nextState;
    }

    private void OnStatRequestFailed()
    {
        pendingKind = KindData;
        // Contract v3: a done without an answer (tag or record) is decided by a status request
        // (commit_seq + last_sig), so it is neither dropped nor sent twice. 429s never get here.
        statFailures++;
        if (statFailures >= MaxNameFailures)
        {
            statState = StatStopped;    // the pending record stays in PlayerData for next session
            QueueError(ErrStatUploadStopped);
            if (debugLog) Debug.LogWarning("[CloudflareStatsUploader] Stat requests keep failing; stopped for this session.");
            return;
        }
        if (statState != StatIdle) statState = StatNeedStatus;  // it may have arrived; ask before resending
    }

    private void MarkStatConfirmed()
    {
        statBackoff = 0f;
        statDoneSent = false;
        statWireKey = "";
        if (statIsTag)
        {
            statIsTag = false;      // the Worker recorded it (or had nothing to link it to)
            if (debugLog) Debug.Log("[CloudflareStatsUploader] Avatar history tag confirmed on the server.");
        }
        else
        {
            if (debugLog) Debug.Log("[CloudflareStatsUploader] Exact numbers confirmed on the server.");
            if (statRecord != null && statRecord.Length >= StatRecordBytes)
                AddExactSent(((int)statRecord[6] << 8) | (int)statRecord[7]);
        }

        // Waiting history tags go before the next queued record. /stat/done just cleared the draft.
        statRecord = null;
        if (StartQueuedTag(true))
        {
            SaveStatPending();
            return;
        }
        // Queue C: a queued record that carries an event of this visit goes before plain ones.
        if (QueueHasEvent())
        {
            StartQueuedEventRecord(true);
            return;
        }

        if (statQueue.Length >= StatRecordBytes)
        {
            // Next avatar in line. /stat/done cleared the server draft, so start from byte 0 straight
            // away; the per-byte echo check still catches it if that assumption is ever wrong.
            byte[] next = new byte[StatRecordBytes];
            for (int i = 0; i < StatRecordBytes; i++) next[i] = statQueue[i];
            statRecordSwap = statQueueSwap[0];
            statRecordEvent = statQueueEvent[0];
            DequeueFirstStat();
            next = WithEvent(next, statRecordEvent);
            statRecord = next;
            statHex = ToHex(next);
            statNext = 0;
            statResets = 0;
            statFailures = 0;
            statState = StatSending;
        }
        else
        {
            statState = StatIdle;
            statRecord = null;
            statRecordEvent = EventNone;
            statHex = "";
            statRecordSwap = -1;
        }
        SaveStatPending();
    }

    /// The 8-byte record plus the event byte when there is one (9 bytes), else the 8 bytes alone.
    private byte[] WithEvent(byte[] rec, int ev)
    {
        int n = ev == EventNone ? StatRecordBytes : StatRecordBytes + 1;
        byte[] r = new byte[n];
        for (int k = 0; k < StatRecordBytes && k < rec.Length; k++) r[k] = rec[k];
        if (ev != EventNone) r[StatRecordBytes] = (byte)ev;
        return r;
    }

    /// Puts this session's entry/switch event on the 8-byte record of the current avatar instead of
    /// sending a separate tag. Only a record of the current swap with the same avatar id, without an
    /// event yet, whose bytes can still be extended (its /stat/done is not already on the way).
    private bool TryAttachEvent(int ev, int id)
    {
        if (statRecord != null && !statIsTag && statRecordSwap == avatarSwapCount &&
            statRecordEvent == EventNone && statRecord.Length >= StatRecordBytes &&
            ((((int)statRecord[6] << 8) | (int)statRecord[7]) == id) &&
            // v3 wire: the event bits sit in payload byte 5, so bytes 0-4 may already be on the
            // server but byte 5 must not be (EnsureStatWire keeps the sent prefix unchanged).
            statNext <= 5 && !statDoneSent && !(requestInFlight && pendingKind == KindStatDone))
        {
            statRecord = WithEvent(statRecord, ev);
            statHex = ToHex(statRecord);
            statRecordEvent = ev;
            return true;
        }
        int n = statQueue.Length / StatRecordBytes;
        for (int i = 0; i < n; i++)
        {
            if (statQueueSwap[i] != avatarSwapCount || statQueueEvent[i] != EventNone) continue;
            int qid = ((int)statQueue[i * StatRecordBytes + 6] << 8) | (int)statQueue[i * StatRecordBytes + 7];
            if (qid != id) continue;
            statQueueEvent[i] = ev;
            return true;
        }
        return false;
    }

    /// Adds a record for another avatar. One entry per avatar swap: a heavier outfit on that avatar
    /// replaces its entry. Oldest entries drop off past MaxQueuedStats.
    private void EnqueueStat(byte[] rec, int swap)
    {
        int n = statQueue.Length / StatRecordBytes;
        for (int i = 0; i < n; i++)
        {
            if (statQueueSwap[i] != swap) continue;
            for (int k = 0; k < StatRecordBytes; k++) statQueue[i * StatRecordBytes + k] = rec[k];
            return;
        }
        if (n >= MaxQueuedStats)
        {
            QueueError(ErrStatQueueOverflow);   // the dropped avatar keeps its bucket row, not its exact numbers
            DequeueFirstStat();
            n--;
        }
        byte[] q = new byte[(n + 1) * StatRecordBytes];
        int[] s = new int[n + 1];
        int[] e = new int[n + 1];
        for (int k = 0; k < n * StatRecordBytes; k++) q[k] = statQueue[k];
        for (int i = 0; i < n; i++) { s[i] = statQueueSwap[i]; e[i] = statQueueEvent[i]; }
        for (int k = 0; k < StatRecordBytes; k++) q[n * StatRecordBytes + k] = rec[k];
        s[n] = swap;
        e[n] = EventNone;
        statQueue = q;
        statQueueSwap = s;
        statQueueEvent = e;
    }

    // ---- avatars the server already knows (from the /visit reply) -------------------------------
    // known_avatar_ids entries: "a1b2", "a1b2:3-2-4", "a1b2:3-2-4:260287" or
    // "a1b2:3-2-4:260287:93:35" (buckets, then the server's exact tri / VRAM MB / mat maxima kept for
    // this id on this connection).
    // Nothing in this list proves WHO or WHICH avatar: ids are 16-bit skeleton hashes (collisions)
    // and the list covers every account on the connection. So the rule is not "is this the same
    // avatar?" but "would sending change anything?": the Worker keeps one row per connection + id
    // with the MAX of each value, so when the server already holds exactly our tri, VRAM and mat,
    // the record we would send is identical and nothing is lost by not sending it, whoever owns
    // the row. Entries without all three exact values are never used to skip. Session memory only.
    private int[] serverKnownIds = new int[0];
    private int[] serverKnownT = new int[0];    // -1 = tiers not given
    private int[] serverKnownV = new int[0];
    private int[] serverKnownM = new int[0];
    private int[] serverKnownTri = new int[0];  // -1 = exact count not given
    private int[] serverKnownVram = new int[0]; // -1 = exact MB not given
    private int[] serverKnownMat = new int[0];  // -1 = exact count not given

    private void ParseKnownAvatarIds(string s)
    {
        if (string.IsNullOrEmpty(s)) return;
        string[] parts = s.Split(new char[] { ',' });
        int[] ids = new int[parts.Length];
        int[] ts = new int[parts.Length];
        int[] vs = new int[parts.Length];
        int[] ms = new int[parts.Length];
        int[] tris = new int[parts.Length];
        int[] vrams = new int[parts.Length];
        int[] mats = new int[parts.Length];
        int n = 0;
        for (int i = 0; i < parts.Length; i++)
        {
            string p = parts[i].Trim();
            if (p.Length < 4) continue;
            int id = HexToInt(p.Substring(0, 4));
            if (id <= 0) continue;                  // malformed, or 0000 (no skeleton)
            int kt = -1, kv = -1, km = -1, ktri = -1, kvram = -1, kmat = -1;
            if (p.Length > 5 && p.IndexOf(':') == 4)
            {
                string[] fields = p.Substring(5).Split(new char[] { ':' });
                string[] tvm = fields[0].Split(new char[] { '-' });
                if (tvm.Length == 3)
                {
                    kt = DigitsToInt(tvm[0]); kv = DigitsToInt(tvm[1]); km = DigitsToInt(tvm[2]);
                    if (kt < 0 || kv < 0 || km < 0) { kt = -1; kv = -1; km = -1; }
                }
                if (kt >= 0 && fields.Length >= 2) ktri = CountToInt(fields[1]);
                if (kt >= 0 && fields.Length >= 4)
                {
                    kvram = CountToInt(fields[2]);
                    kmat = CountToInt(fields[3]);
                }
            }
            ids[n] = id; ts[n] = kt; vs[n] = kv; ms[n] = km; tris[n] = ktri; vrams[n] = kvram; mats[n] = kmat; n++;
        }
        serverKnownIds = new int[n]; serverKnownT = new int[n]; serverKnownV = new int[n]; serverKnownM = new int[n];
        serverKnownTri = new int[n]; serverKnownVram = new int[n]; serverKnownMat = new int[n];
        for (int i = 0; i < n; i++)
        {
            serverKnownIds[i] = ids[i]; serverKnownT[i] = ts[i]; serverKnownV[i] = vs[i]; serverKnownM[i] = ms[i];
            serverKnownTri[i] = tris[i]; serverKnownVram[i] = vrams[i]; serverKnownMat[i] = mats[i];
        }
        if (debugLog) Debug.Log("[CloudflareStatsUploader] Server already has " + n + " avatar id(s) for this connection.");
    }

    /// The current avatar is not in this world's body memory but the server already holds exactly
    /// the record we would send (same id, same exact tri / VRAM MB / mat as its maxima): record it as
    /// reported (body memory, exact-sent ids) and skip /scan + the exact record. Any difference, or
    /// any value not given by the Worker, means sending could change something -> send as usual.
    private bool TryAdoptServerKnown(int t, int v, int m)
    {
        if (serverKnownIds.Length == 0 || !bodyValid) return false;
        int id = CurrentAvatarId();
        if (id == 0) return false;
        int k = -1;
        for (int i = 0; i < serverKnownIds.Length; i++) if (serverKnownIds[i] == id) { k = i; break; }
        if (k < 0) return false;

        int kt = serverKnownT[k], kv = serverKnownV[k], km = serverKnownM[k];
        int ktri = serverKnownTri[k], kvram = serverKnownVram[k], kmat = serverKnownMat[k];
        // All three exact values are required. Without them (older Worker formats) the record we
        // would send may differ from what the server holds -> send as usual.
        if (kt < 0 || ktri < 0 || kvram < 0 || kmat < 0) return false;
        // Exactly equal on every value, with VRAM rounded the same way as the record we would send.
        // Heavier: the new maximum must land. Lighter: the bucket row of this outfit would be new.
        if (peakTris != ktri || Mathf.RoundToInt(peakVramMB) != kvram || peakMats != kmat) return false;
        if (t != kt || v != kv || m != km) return false;    // consistency check on the given buckets

        int rt = kt, rv = kv, rm = km;
        if (rt > sentT) sentT = rt;
        if (rv > sentV) sentV = rv;
        if (rm > sentM) sentM = rm;
        peakReported = true;
        bodyIndex = MergeBody(bodyA, bodyB, bodyC, bodyEye, sentT, sentV, sentM, id);
        SaveBodies();
        AddExactSent(id);       // no backfill for it either
        if (debugLog) Debug.Log("[CloudflareStatsUploader] Avatar id " + id + ": the server already holds this exact record (" +
                                ktri + " tris, " + kvram + " MB, " + kmat + " mats); not sent again in this world.");
        return true;
    }

    private int HexToInt(string h)
    {
        string lower = h.ToLower();
        int r = 0;
        for (int i = 0; i < lower.Length; i++)
        {
            int d = HexDigits.IndexOf(lower.Substring(i, 1));
            if (d < 0) return -1;
            r = r * 16 + d;
        }
        return r;
    }

    /// Exact triangle count field: up to 8 decimal digits (24-bit maximum is 16,777,215).
    private int CountToInt(string s)
    {
        if (string.IsNullOrEmpty(s) || s.Length > 8) return -1;
        int r = 0;
        for (int i = 0; i < s.Length; i++)
        {
            int d = "0123456789".IndexOf(s.Substring(i, 1));
            if (d < 0) return -1;
            r = r * 10 + d;
        }
        return r;
    }

    private int DigitsToInt(string s)
    {
        if (string.IsNullOrEmpty(s) || s.Length > 3) return -1;
        int r = 0;
        for (int i = 0; i < s.Length; i++)
        {
            int d = "0123456789".IndexOf(s.Substring(i, 1));
            if (d < 0) return -1;
            r = r * 10 + d;
        }
        return r;
    }

    // ---- queue C helpers -------------------------------------------------------------------------
    private const int MaxEventStreak = 8;       // stat requests in a row before the name gets one
    private int eventStreak = 0;

    private bool NamePending()
    {
        return sendPlayerName && NameShareOn() && NameUrlsReady() &&
               nameState != NameConfirmed && nameState != NameStopped;
    }

    private bool QueueHasEvent()
    {
        for (int i = 0; i < statQueueEvent.Length; i++)
            if (statQueueEvent[i] != EventNone) return true;
        return false;
    }

    private bool CurrentIsEvent()
    {
        return statRecord != null && statState != StatIdle && statState != StatStopped &&
               (statIsTag || statRecordEvent != EventNone);
    }

    /// The current plain record has bytes of its own on the server (or is in a collision / reset
    /// cycle): it must finish before anything else uses the stat draft.
    private bool PlainRecordInProgress()
    {
        if (statRecord == null || statIsTag || statRecordEvent != EventNone) return false;
        if (statState == StatIdle || statState == StatStopped) return false;
        if (statNext > 0 || statState == StatNeedReset || statState == StatWaiting) return true;
        // Resumed from an earlier session with its own prefix still on the server (known from a
        // recent piggybacked reply): treat it as in progress rather than park it and later have
        // to reset that prefix.
        return Time.time - knownStatDraftTime <= KnownDraftSeconds && knownStatDraft.Length > 0 &&
               statHex.StartsWith(knownStatDraft);
    }

    /// An event of this visit is being sent, or a record is already part-way on the server (never
    /// cut, and not left half-written while a long name goes out): the stat stream runs ahead of
    /// the name. A queued event waiting behind such a record starts right after it.
    private bool HasEventWork()
    {
        if (statState == StatStopped) return false;
        return CurrentIsEvent() || PlainRecordInProgress();
    }

    /// If an event is waiting and the current plain record has not started, park that record at the
    /// front of the queue and bring the event forward (a queued event record, or let the tag start).
    private void PromoteEventWork()
    {
        if (requestInFlight || statState == StatStopped) return;
        if (tagQueue.Length == 0 && !QueueHasEvent()) return;
        if (CurrentIsEvent()) return;
        if (statRecord != null)
        {
            if (PlainRecordInProgress()) return;
            bool draftClear = statState == StatSending && statNext == 0;   // just after a done
            PushFrontStat(statRecord, statRecordSwap);
            statRecord = null;
            statHex = "";
            statState = StatIdle;
            if (debugLog) Debug.Log("[CloudflareStatsUploader] Plain record parked behind this visit's event.");
            if (tagQueue.Length > 0) { StartQueuedTag(draftClear); return; }
            StartQueuedEventRecord(draftClear);
            return;
        }
        // Idle stream: start the waiting tag (or queued event record) now, so it counts as event
        // work and runs ahead of the name in this same loop.
        if (tagQueue.Length > 0) { StartQueuedTag(false); return; }
        StartQueuedEventRecord(false);
    }

    /// Moves the first queued record that carries an event into the stream.
    private void StartQueuedEventRecord(bool draftClear)
    {
        int n = statQueue.Length / StatRecordBytes;
        for (int i = 0; i < n; i++)
        {
            if (statQueueEvent[i] == EventNone) continue;
            byte[] rec = new byte[StatRecordBytes];
            for (int k = 0; k < StatRecordBytes; k++) rec[k] = statQueue[i * StatRecordBytes + k];
            int swap = statQueueSwap[i];
            int ev = statQueueEvent[i];
            RemoveQueuedStatAt(i);
            statRecord = WithEvent(rec, ev);
            statHex = ToHex(statRecord);
            statRecordSwap = swap;
            statRecordEvent = ev;
            statIsTag = false;
            statNext = 0;
            statResets = 0;
            statFailures = 0;
            statBackoff = 0f;
            statState = draftClear ? StatSending : StatNeedStatus;
            SaveStatPending();
            return;
        }
    }

    /// Puts a record back at the front of the queue, event-less (only used for plain records).
    /// The queue may hold one more than MaxQueuedStats for a moment; nothing is dropped.
    private void PushFrontStat(byte[] rec, int swap)
    {
        if (rec == null || rec.Length < StatRecordBytes) return;
        int n = statQueue.Length / StatRecordBytes;
        byte[] q = new byte[(n + 1) * StatRecordBytes];
        int[] s = new int[n + 1];
        int[] e = new int[n + 1];
        for (int k = 0; k < StatRecordBytes; k++) q[k] = rec[k];
        for (int k = 0; k < n * StatRecordBytes; k++) q[StatRecordBytes + k] = statQueue[k];
        s[0] = swap;
        e[0] = EventNone;
        for (int i = 0; i < n; i++) { s[i + 1] = statQueueSwap[i]; e[i + 1] = statQueueEvent[i]; }
        statQueue = q;
        statQueueSwap = s;
        statQueueEvent = e;
    }

    private void RemoveQueuedStatAt(int idx)
    {
        int n = statQueue.Length / StatRecordBytes;
        if (idx < 0 || idx >= n) return;
        byte[] q = new byte[(n - 1) * StatRecordBytes];
        int[] s = new int[n - 1];
        int[] e = new int[n - 1];
        int j = 0;
        for (int i = 0; i < n; i++)
        {
            if (i == idx) continue;
            for (int k = 0; k < StatRecordBytes; k++) q[j * StatRecordBytes + k] = statQueue[i * StatRecordBytes + k];
            s[j] = statQueueSwap[i];
            e[j] = statQueueEvent[i];
            j++;
        }
        statQueue = q;
        statQueueSwap = s;
        statQueueEvent = e;
    }

    private void DequeueFirstStat()
    {
        int n = statQueue.Length / StatRecordBytes;
        if (n <= 0) return;
        byte[] q = new byte[(n - 1) * StatRecordBytes];
        int[] s = new int[n - 1];
        int[] e = new int[n - 1];
        for (int k = 0; k < q.Length; k++) q[k] = statQueue[k + StatRecordBytes];
        for (int i = 0; i < n - 1; i++) { s[i] = statQueueSwap[i + 1]; e[i] = statQueueEvent[i + 1]; }
        statQueue = q;
        statQueueSwap = s;
        statQueueEvent = e;
    }

    /// PlayerData holds the record being sent followed by the queue, so nothing is lost on leaving.
    private void SaveStatPending()
    {
        if (!persistSentBuckets || storageFull) return;
        int head = statRecord != null && !statIsTag ? StatRecordBytes : 0;     // tags are not resumed
        byte[] all = new byte[head + statQueue.Length];
        for (int k = 0; k < head; k++) all[k] = statRecord[k];
        for (int k = 0; k < statQueue.Length; k++) all[head + k] = statQueue[k];
        PlayerData.SetBytes(StatPendingKey, all);
    }

    private bool StatUrlsReady()
    {
        return ChannelUrlsReady();      // contract v3: stats go through the channel URLs
    }

    // ---- 4-channel transport (contract v3) ---------------------------------------------------------

    private bool ChannelUrlsReady()
    {
        return chClaimUrl != null && chByteUrls != null && chByteUrls.Length >= ChannelCount * 256 &&
               chStatusUrls != null && chStatusUrls.Length >= ChannelCount &&
               chResetUrls != null && chResetUrls.Length >= ChannelCount &&
               chDoneStatUrls != null && chDoneStatUrls.Length >= ChannelCount &&
               chDoneNameUrls != null && chDoneNameUrls.Length >= ChannelCount;
    }

    /// The stat stream has bytes of its current item on the channel (or is resetting / finishing it).
    private bool StatHoldsChannel()
    {
        if (statRecord == null || statState == StatIdle || statState == StatStopped) return false;
        return statNext > 0 || statState == StatNeedReset || statDoneSent;
    }

    /// The name stream has bytes of the name on the channel (or is resetting / finishing it).
    private bool NameHoldsChannel()
    {
        if (nameState == NameNotStarted || nameState == NameConfirmed || nameState == NameStopped) return false;
        return nameNext > 0 || nameState == NameNeedReset || nameDoneSent;
    }

    /// No channel yet: ask for one (unless told to wait). Returns true when the claim went out.
    private bool TryClaimChannel()
    {
        if (chClaimUrl == null || Time.time < chWaitUntil) return false;
        requestInFlight = true;
        pendingKind = KindClaim;
        lastSendTime = Time.time;
        pendingUrlStr = chClaimUrl.Get();
        if (debugLog) Debug.Log("[CloudflareStatsUploader] Claiming a channel.");
        VRCStringDownloader.LoadUrl(chClaimUrl, (IUdonEventReceiver)this);
        return true;
    }

    private void HandleClaimReply(string json)
    {
        DataDictionary d = ParseDict(json);
        CountJsonReply(d != null);
        if (d == null) { chWaitUntil = Time.time + ClaimRetryFallbackSeconds; return; }
        if (!ReadBool(d, "ok", false) || ReadNumber(d, "ch", -1.0) < 0.0)
        {
            WaitForChannel(d);
            return;
        }
        AdoptChannel(d);
    }

    /// The /visit reply carries a claim too (contract v3). Channels full: the visit is still recorded;
    /// wait, then claim with /ch/claim.
    private void AdoptVisitClaim(DataDictionary d)
    {
        if (ReadNumber(d, "ch", -1.0) >= 0.0 && HasKey(d, "lease_gen")) { AdoptChannel(d); return; }
        if (HasKey(d, "claim_error") || HasKey(d, "retry_after_s")) WaitForChannel(d);
    }

    private void WaitForChannel(DataDictionary d)
    {
        float wait = (float)ReadNumber(d, "retry_after_s", ClaimRetryFallbackSeconds);
        if (wait < 5f) wait = 5f;
        if (wait > 120f) wait = 120f;
        chWaitUntil = Time.time + wait;
        if (debugLog) Debug.Log("[CloudflareStatsUploader] All channels busy on this connection; waiting " + wait + " s.");
    }

    private void AdoptChannel(DataDictionary d)
    {
        int ch = (int)ReadNumber(d, "ch", -1.0);
        if (ch < 0 || ch >= ChannelCount) { chWaitUntil = Time.time + ClaimRetryFallbackSeconds; return; }
        chIndex = ch;
        chLeaseGen = (int)ReadNumber(d, "lease_gen", 0.0);
        chNonce = (int)ReadNumber(d, "nonce", 0.0);
        chCommitSeq = (int)ReadNumber(d, "commit_seq", 0.0);
        chRev = (int)ReadNumber(d, "rev", -1.0);
        chDraftEmpty = true;            // a fresh lease starts with an empty draft
        chWaitUntil = 0f;
        chClaimTime = Time.time;
        chActive = false;
        // Anything built for an earlier lease starts over on this one.
        ResetStreamsForNewLease();
        if (debugLog) Debug.Log("[CloudflareStatsUploader] Got channel " + chIndex + " (lease " + chLeaseGen + ").");
    }

    /// A lease claimed by /visit (or a claim) that never got a byte expires 45 s later, without
    /// quarantine. Using it after that only earns slot_expired and a claim, so claim straight away.
    private void DropStalePendingLease()
    {
        if (chIndex < 0 || chActive || Time.time - chClaimTime <= PendingUseSeconds) return;
        if (debugLog) Debug.Log("[CloudflareStatsUploader] Pending channel " + chIndex + " unused for 40 s; claiming a fresh one.");
        chIndex = -1;
        chRev = -1;
        chDraftEmpty = false;
    }

    /// The lease is gone (expired, quarantined or taken over): drop it and start the current items
    /// again on the next lease. A done that may have landed on the old lease was already checked
    /// (CommitIsOurs) before getting here.
    private void LoseChannel()
    {
        if (debugLog) Debug.Log("[CloudflareStatsUploader] Lost channel " + chIndex + "; claiming again.");
        chIndex = -1;
        chRev = -1;
        chDraftEmpty = false;
        chActive = false;
        ResetStreamsForNewLease();
    }

    private void ResetStreamsForNewLease()
    {
        if (nameState != NameNotStarted && nameState != NameConfirmed && nameState != NameStopped)
        {
            nameNext = 0;
            nameDoneSent = false;
            nameWireKey = "";
            if (nameState == NameWaiting || nameState == NameNeedReset || nameState == NameSending) nameState = NameNeedStatus;
        }
        if (statState != StatIdle && statState != StatStopped)
        {
            statNext = 0;
            statDoneSent = false;
            statWireKey = "";
            statState = StatNeedStatus;
        }
    }

    /// Common checks on every channel reply. Returns false when it already decided what happens next.
    private bool ChannelPreamble(DataDictionary d, int kind, bool isName)
    {
        int lg = (int)ReadNumber(d, "lease_gen", -1.0);
        int rev = (int)ReadNumber(d, "rev", -1.0);

        if (!ReadBool(d, "ok", true))
        {
            string err = ReadString(d, "error");
            if (err == "slot_expired" || err == "slot_quarantined") { LoseChannel(); return false; }
            if (err == "check_mismatch" || err == "bad_stat_length" || err == "reserved_event_flag" ||
                err == "invalid_name_encoding" || err == "bad_name_length")
            {
                // The Worker cleared the draft. Ask status first (fresh nonce / commit_seq: a check
                // built on stale values would only be refused again), then resend from byte 0.
                if (debugLog) Debug.LogWarning("[CloudflareStatsUploader] Channel commit refused (" + err + "); resending.");
                chDraftEmpty = false;
                if (isName) { nameNext = 0; nameDoneSent = false; nameWireKey = ""; CountReset(NameNeedStatus); }
                else { statNext = 0; statDoneSent = false; statWireKey = ""; CountStatReset(StatNeedStatus); }
                return false;
            }
            StreamNeedStatus(isName);   // concurrent_commit_race, draft_too_short, anything new
            return false;
        }

        if (chIndex >= 0 && lg >= 0 && lg != chLeaseGen) { LoseChannel(); return false; }
        string st = ReadString(d, "state");
        if (st == "free" || st == "quarantine") { LoseChannel(); return false; }

        // rev only moves forward on one lease: an older one is a reply that was overtaken.
        if (rev >= 0)
        {
            if (rev < chRev) { StreamNeedStatus(isName); return false; }
            chRev = rev;
        }
        if (kind == KindNameByte || kind == KindStatByte || st == "active") chActive = true;
        if (HasKey(d, "commit_seq")) chCommitSeq = (int)ReadNumber(d, "commit_seq", chCommitSeq);
        if (HasKey(d, "nonce") && (st == "" || st == "active" || st == "pending"))
            chNonce = (int)ReadNumber(d, "nonce", chNonce);
        return true;
    }

    private void StreamNeedStatus(bool isName)
    {
        if (isName)
        {
            if (nameState != NameNotStarted && nameState != NameConfirmed && nameState != NameStopped) nameState = NameNeedStatus;
        }
        else if (statState != StatIdle && statState != StatStopped) statState = StatNeedStatus;
    }

    /// True when this status reply shows our done went in on our lease: commit_seq moved on by one
    /// from the one the check was built for, and the last commit is exactly our item.
    private bool CommitIsOurs(DataDictionary d, int s0, string sig)
    {
        if (chIndex < 0 && chLeaseGen == 0) return false;
        int lg = (int)ReadNumber(d, "lease_gen", -1.0);
        if (lg != chLeaseGen) return false;
        int seq = (int)ReadNumber(d, "commit_seq", -1.0);
        return seq == s0 + 1 && ReadString(d, "last_sig") == sig;
    }

    /// A commit went in: commit_seq and the (rotated) nonce for the next item, and an empty draft.
    private void NoteCommit(DataDictionary d)
    {
        if (HasKey(d, "commit_seq")) chCommitSeq = (int)ReadNumber(d, "commit_seq", chCommitSeq + 1);
        else chCommitSeq++;
        if (HasKey(d, "nonce")) chNonce = (int)ReadNumber(d, "nonce", chNonce);
        int rev = (int)ReadNumber(d, "rev", -1.0);
        if (rev > chRev) chRev = rev;
        chDraftEmpty = true;
    }

    /// Wire bytes of the current stat item for this lease and commit_seq. Rebuilt when any of them
    /// changed; if bytes already on the server would change, the item restarts with a reset.
    private void EnsureStatWire()
    {
        if (statRecord == null) return;
        byte[] payload = StatWirePayload();
        string ph = ToHex(payload);
        string key = ph + "|" + chLeaseGen + "|" + chCommitSeq + "|" + chNonce;
        if (key == statWireKey && statWire != null) return;

        string oldSig = statWireSig;
        string oldHex = statWireHex;
        byte[] chk = Check2(payload, chCommitSeq, chNonce);
        byte[] w = new byte[payload.Length + CheckBytes];
        for (int i = 0; i < payload.Length; i++) w[i] = payload[i];
        w[payload.Length] = chk[0];
        w[payload.Length + 1] = chk[1];
        statWire = w;
        statWireHex = ToHex(w);
        statWireKey = key;
        statWireSig = "stat:" + ph;
        statS0 = chCommitSeq;
        if (statWireSig != oldSig) statDoneSent = false;
        if (statNext > 0)
        {
            int n = statNext * 2;
            if (statNext > w.Length || oldHex.Length < n || statWireHex.Substring(0, n) != oldHex.Substring(0, n))
            {
                statNext = 0;
                statDoneSent = false;
                statState = StatNeedReset;
            }
        }
    }

    /// Same for the name. Returns false when the name cannot be sent at all.
    private bool EnsureNameWire()
    {
        if (string.IsNullOrEmpty(nameText)) return false;
        string key = nameHex + "|" + chLeaseGen + "|" + chCommitSeq + "|" + chNonce;
        if (key == nameWireKey && nameWire != null) return true;

        string oldHex = nameWireHex;
        byte[] payload = NameWirePayload();
        if (payload.Length == 0 || payload.Length + CheckBytes > MaxWireBytes) { nameState = NameStopped; return false; }
        byte[] chk = Check2(payload, chCommitSeq, chNonce);
        byte[] w = new byte[payload.Length + CheckBytes];
        for (int i = 0; i < payload.Length; i++) w[i] = payload[i];
        w[payload.Length] = chk[0];
        w[payload.Length + 1] = chk[1];
        nameWire = w;
        nameWireHex = ToHex(w);
        nameWireKey = key;
        nameWireSig = "name:" + ToHex(payload);
        nameS0 = chCommitSeq;
        if (nameNext > 0)
        {
            int n = nameNext * 2;
            if (nameNext > w.Length || oldHex.Length < n || nameWireHex.Substring(0, n) != oldHex.Substring(0, n))
            {
                nameNext = 0;
                nameDoneSent = false;
                nameState = NameNeedReset;
            }
        }
        return true;
    }

    /// Internal stat item -> v3 wire payload. Internal records stay v2 (and PlayerData keeps them as
    /// 8-byte v2), so nothing stored by older builds needs migrating.
    ///   tag:    entry 2 B unchanged; switch 3 B 01 {hi}{lo} -> 02 {hi}{lo}
    ///   record: v2 (mat 12 bits) + optional 9th event byte -> v3 (mat 10 bits, 1023 = ">=1023",
    ///           event in the low 2 bits of byte 5)
    private byte[] StatWirePayload()
    {
        if (statIsTag)
        {
            byte[] t = new byte[statRecord.Length];
            for (int i = 0; i < t.Length; i++) t[i] = statRecord[i];
            if (t.Length == 3) t[0] = (byte)EventSwitch;
            return t;
        }
        int vram = ((int)statRecord[3] << 4) | ((int)statRecord[4] >> 4);
        int mat = (((int)statRecord[4] & 0x0F) << 8) | (int)statRecord[5];
        if (mat > 1023) mat = 1023;
        int ev = statRecord.Length > StatRecordBytes ? ((int)statRecord[StatRecordBytes] & 0x03) : EventNone;
        if (ev == 3) ev = EventNone;    // reserved; never sent
        byte[] r = new byte[StatRecordBytes];
        r[0] = statRecord[0];
        r[1] = statRecord[1];
        r[2] = statRecord[2];
        r[3] = (byte)((vram >> 4) & 0xFF);
        r[4] = (byte)(((vram & 0x0F) << 4) | ((mat >> 6) & 0x0F));
        r[5] = (byte)(((mat & 0x3F) << 2) | ev);
        r[6] = statRecord[6];
        r[7] = statRecord[7];
        return r;
    }

    /// FE + one byte per character when the name is Thai (with ASCII): Thai U+0E00..0E7F ->
    /// 0x80 + offset, ASCII as is. Anything else stays UTF-8 (which never contains the byte FE).
    private byte[] NameWirePayload()
    {
        string s = nameText;
        bool thai = false;
        bool packable = s.Length > 0;
        for (int i = 0; i < s.Length; i++)
        {
            int c = (int)s[i];
            if (c >= 0x0E00 && c <= 0x0E7F) thai = true;
            else if (c < 0x01 || c > 0x7F) { packable = false; break; }
        }
        if (thai && packable)
        {
            byte[] r = new byte[s.Length + 1];
            r[0] = 0xFE;
            for (int i = 0; i < s.Length; i++)
            {
                int c = (int)s[i];
                r[i + 1] = c >= 0x0E00 ? (byte)(0x80 + (c - 0x0E00)) : (byte)c;
            }
            return r;
        }
        return nameBytes != null ? nameBytes : new byte[0];
    }

    /// 2 check bytes = CRC-16/CCITT-FALSE(payload || commit_seq u16be) XOR nonce. Lets the Worker
    /// refuse a draft built for another lease or commit by accident; it is not authentication.
    private byte[] Check2(byte[] payload, int seq, int nonce)
    {
        int c = 0xFFFF;
        int len = payload.Length + 2;
        for (int i = 0; i < len; i++)
        {
            int b = i < payload.Length ? (int)payload[i] : (i == payload.Length ? ((seq >> 8) & 0xFF) : (seq & 0xFF));
            c ^= b << 8;
            for (int k = 0; k < 8; k++) c = (c & 0x8000) != 0 ? ((c << 1) ^ 0x1021) & 0xFFFF : (c << 1) & 0xFFFF;
        }
        c ^= nonce & 0xFFFF;
        byte[] o = new byte[2];
        o[0] = (byte)((c >> 8) & 0xFF);
        o[1] = (byte)(c & 0xFF);
        return o;
    }

    private DataDictionary ParseDict(string json)
    {
        if (string.IsNullOrEmpty(json)) return null;
        DataToken root;
        if (!VRCJson.TryDeserializeFromJson(json, out root)) return null;
        if (root.TokenType != TokenType.DataDictionary) return null;
        return root.DataDictionary;
    }

    private bool HasKey(DataDictionary d, string key)
    {
        DataToken v;
        return d.TryGetValue(key, out v);
    }

    // ---- body memory: recognise an avatar worn before -------------------------------------------

    /// Works out which body the player is wearing and, if it was worn before in this world, restores the
    /// tiers already reported for it. Retried every loop until the skeleton is readable; an avatar
    /// without humanoid limbs simply falls back to "new avatar" behaviour.
    private void ResolveBody()
    {
        if (!ComputeBody()) return;
        bodyResolved = true;

        bodyIndex = FindBody(bodyA, bodyB, bodyC, bodyEye);
        if (bodyIndex < 0)
        {
            if (debugLog)
                Debug.Log("[CloudflareStatsUploader] New body " + bodyA + "/" + bodyB + "/" + bodyC + " eye " + bodyEye +
                          ", avatar id " + HashAvatarId(bodyA, bodyB, bodyC, bodyEye) + ".");
            return;
        }

        int r = bodyIndex * BodyRecordSize;
        int pt = bodies[r + 4];
        int pv = bodies[r + 5];
        int pm = bodies[r + 6];
        if (pt > sentT) sentT = pt;
        if (pv > sentV) sentV = pv;
        if (pm > sentM) sentM = pm;
        peakReported = true;
        if (debugLog)
            Debug.Log("[CloudflareStatsUploader] Worn before; already reported up to " +
                      sentT + "-" + sentV + "-" + sentM + ". Only a heavier outfit will be sent.");
    }

    /// Limb proportions of the local avatar. Each segment is a single rigid bone, so the numbers do not
    /// move with pose; dividing by the total removes avatar scaling; outfit toggles never touch bones.
    /// Three bytes are enough because the fourth proportion is whatever is left of the total.
    private bool ComputeBody()
    {
        VRCPlayerApi p = Networking.LocalPlayer;
        if (!Utilities.IsValid(p)) return false;

        float thigh = Seg(p, HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg) +
                      Seg(p, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg);
        float shin = Seg(p, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot) +
                     Seg(p, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot);
        float upper = Seg(p, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm) +
                      Seg(p, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm);
        float fore = Seg(p, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand) +
                     Seg(p, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand);

        // A missing bone makes Seg return a large negative number, which fails this check.
        if (thigh <= 0.0001f || shin <= 0.0001f || upper <= 0.0001f || fore <= 0.0001f)
        {
            bodyValid = false;
            return false;
        }

        float total = thigh + shin + upper + fore;
        bodyA = ToProportionByte(thigh / total);
        bodyB = ToProportionByte(shin / total);
        bodyC = ToProportionByte(upper / total);

        // Eye height covers what the limbs do not (torso, neck, head, view point). Dividing by the
        // limb total removes avatar scaling, like the proportions above.
        float eye = p.GetAvatarEyeHeightAsMeters();
        bodyEye = 0;
        if (eye > 0.0001f)
        {
            int e = Mathf.RoundToInt(eye / total * EyeScale);
            if (e < 1) e = 1;
            if (e > 255) e = 255;
            bodyEye = (byte)e;
        }
        bodyValid = true;
        return true;
    }

    /// The avatar id to send with the current avatar's record: 0 without a humanoid skeleton; the id
    /// stored with this body when it was worn before in this world (so it never wobbles here);
    /// otherwise a fresh hash of the coarsened proportions.
    private int CurrentAvatarId()
    {
        if (rememberAvatarBodies && !bodyResolved) ResolveBody();   // finds the stored id, if any
        if (!bodyValid && !ComputeBody()) return 0;
        if (bodyIndex >= 0)
        {
            int r = bodyIndex * BodyRecordSize;
            int stored = ((int)bodies[r + 7] << 8) | (int)bodies[r + 8];
            if (stored != 0) return stored;
        }
        return HashAvatarId(bodyA, bodyB, bodyC, bodyEye);
    }

    /// 16-bit FNV-1a over the four binned values. long arithmetic keeps every product below 2^57, so
    /// Udon never relies on integer overflow behaviour. Never returns 0 (reserved for "no skeleton").
    private int HashAvatarId(byte a, byte b, byte c, byte eye)
    {
        long h = 2166136261L;
        h = ((h ^ (long)(a / IdLimbBin)) * 16777619L) & 0xFFFFFFFFL;
        h = ((h ^ (long)(b / IdLimbBin)) * 16777619L) & 0xFFFFFFFFL;
        h = ((h ^ (long)(c / IdLimbBin)) * 16777619L) & 0xFFFFFFFFL;
        h = ((h ^ (long)(eye / IdEyeBin)) * 16777619L) & 0xFFFFFFFFL;
        int id = (int)((h ^ (h >> 16)) & 0xFFFFL);
        return id == 0 ? 1 : id;
    }

    private float Seg(VRCPlayerApi p, HumanBodyBones a, HumanBodyBones b)
    {
        Vector3 pa = p.GetBonePosition(a);
        Vector3 pb = p.GetBonePosition(b);
        if (pa == Vector3.zero || pb == Vector3.zero) return -1000f;    // bone not on this avatar
        return Vector3.Distance(pa, pb);
    }

    private byte ToProportionByte(float ratio)
    {
        int v = Mathf.RoundToInt(ratio * 512f);
        if (v < 0) v = 0;
        if (v > 255) v = 255;
        return (byte)v;
    }

    /// Index of a stored body within tolerance on all three proportions and the eye ratio, or -1.
    /// An eye byte of 0 (unknown: migrated v1 record or unreadable eye height) matches any eye.
    private int FindBody(byte a, byte b, byte c, byte eye)
    {
        int count = bodies.Length / BodyRecordSize;
        for (int i = 0; i < count; i++)
        {
            int r = i * BodyRecordSize;
            if (Mathf.Abs((int)bodies[r] - (int)a) <= BodyTolerance &&
                Mathf.Abs((int)bodies[r + 1] - (int)b) <= BodyTolerance &&
                Mathf.Abs((int)bodies[r + 2] - (int)c) <= BodyTolerance &&
                (bodies[r + 3] == 0 || eye == 0 || Mathf.Abs((int)bodies[r + 3] - (int)eye) <= EyeTolerance))
                return i;
        }
        return -1;
    }

    /// Adds a body or raises its stored tiers. Returns its index, or -1 if the table is full.
    /// A record that had no eye byte or avatar id yet (migrated from v1) is filled in here.
    private int MergeBody(byte a, byte b, byte c, byte eye, int t, int v, int m, int id)
    {
        if (id < 0 || id > 0xFFFF) id = 0;
        int i = FindBody(a, b, c, eye);
        if (i >= 0)
        {
            int r = i * BodyRecordSize;
            if (bodies[r + 3] == 0 && eye != 0) bodies[r + 3] = eye;
            if (t > bodies[r + 4]) bodies[r + 4] = (byte)t;
            if (v > bodies[r + 5]) bodies[r + 5] = (byte)v;
            if (m > bodies[r + 6]) bodies[r + 6] = (byte)m;
            if (bodies[r + 7] == 0 && bodies[r + 8] == 0 && id != 0)
            {
                bodies[r + 7] = (byte)(id >> 8);
                bodies[r + 8] = (byte)(id & 0xFF);
            }
            return i;
        }

        int count = bodies.Length / BodyRecordSize;
        if (count >= MaxBodies)
        {
            if (debugLog && !bodiesFullLogged)
            {
                bodiesFullLogged = true;
                Debug.LogWarning("[CloudflareStatsUploader] Body memory full (" + MaxBodies +
                                 " avatars); further avatars are not remembered.");
            }
            return -1;
        }

        byte[] grown = new byte[bodies.Length + BodyRecordSize];
        for (int k = 0; k < bodies.Length; k++) grown[k] = bodies[k];
        int n = bodies.Length;
        grown[n] = a;
        grown[n + 1] = b;
        grown[n + 2] = c;
        grown[n + 3] = eye;
        grown[n + 4] = (byte)(t < 0 ? 0 : t);
        grown[n + 5] = (byte)(v < 0 ? 0 : v);
        grown[n + 6] = (byte)(m < 0 ? 0 : m);
        grown[n + 7] = (byte)(id >> 8);
        grown[n + 8] = (byte)(id & 0xFF);
        bodies = grown;
        return count;
    }

    private void SaveBodies()
    {
        if (!persistSentBuckets || storageFull) return;
        PlayerData.SetBytes(BodiesKey, bodies);
    }

    /// Copies fixed-size records into wider ones; the extra bytes stay 0. Partial records are dropped.
    private byte[] WidenRecords(byte[] src, int fromSize, int toSize)
    {
        if (src == null) return new byte[0];
        int n = src.Length / fromSize;
        byte[] dst = new byte[n * toSize];
        for (int i = 0; i < n; i++)
            for (int k = 0; k < fromSize; k++)
                dst[i * toSize + k] = src[i * fromSize + k];
        return dst;
    }

    /// v1 body record a,b,c,t,v,m -> v2 a,b,c,eye=0,t,v,m,id=0,0.
    private byte[] WidenBodiesV1(byte[] src)
    {
        if (src == null) return new byte[0];
        int n = src.Length / BodyRecordSizeV1;
        if (n > MaxBodies) n = MaxBodies;
        byte[] dst = new byte[n * BodyRecordSize];
        for (int i = 0; i < n; i++)
        {
            int s = i * BodyRecordSizeV1;
            int d = i * BodyRecordSize;
            dst[d] = src[s];
            dst[d + 1] = src[s + 1];
            dst[d + 2] = src[s + 2];
            dst[d + 4] = src[s + 3];
            dst[d + 5] = src[s + 4];
            dst[d + 6] = src[s + 5];
        }
        return dst;
    }

    // ---- Layer 1: VRChat Persistence ------------------------------------------------------------

    /// PlayerData for this player has finished loading. Until this fires, GetBytes would read nothing
    /// and we would treat every bucket as unsent.
    public override void OnPlayerRestored(VRCPlayerApi player)
    {
        if (!Utilities.IsValid(player) || !player.isLocal) return;

        int bytes = (TotalUrls + 7) / 8;
        if (sentBits == null) sentBits = new byte[bytes];

        // Name: the player's own on/off choice, and which name the server already confirmed.
        if (PlayerData.HasKey(player, NameShareKey))
        {
            nameShare = PlayerData.GetInt(player, NameShareKey) != 0;
            nameShareLoaded = true;
        }
        if (PlayerData.HasKey(player, NameConfirmedKey))
            confirmedHex = PlayerData.GetString(player, NameConfirmedKey);
        if (nameState == NameNotStarted || nameState == NameNeedStatus)
            nameState = NameNotStarted;     // re-read against the restored cache

        // Exact numbers that were still on their way when the player last left: resume them.
        // Records saved by an older build are 6 bytes; they are widened with avatar id 0 ("unknown",
        // stored as null by the Worker) rather than dropped, and the old key is emptied.
        byte[] pending = null;
        if (statState == StatIdle && PlayerData.HasKey(player, StatPendingKey))
            pending = PlayerData.GetBytes(player, StatPendingKey);
        else if (statState == StatIdle && PlayerData.HasKey(player, StatPendingKeyV1))
        {
            pending = WidenRecords(PlayerData.GetBytes(player, StatPendingKeyV1), StatRecordBytesV1, StatRecordBytes);
            if (persistSentBuckets && !storageFull)
            {
                PlayerData.SetBytes(StatPendingKey, pending);
                PlayerData.SetBytes(StatPendingKeyV1, new byte[0]);
            }
        }
        if (pending != null)
        {
            // Layout: the record that was being sent, then any queued records of other avatars.
            int records = pending.Length / StatRecordBytes;
            if (records > 0)
            {
                byte[] first = new byte[StatRecordBytes];
                for (int k = 0; k < StatRecordBytes; k++) first[k] = pending[k];
                statRecord = first;
                statHex = ToHex(first);
                statRecordSwap = -1;    // from an earlier session: never the avatar worn now
                statRecordEvent = EventNone;    // and never an entry/switch of this visit
                statNext = 0;
                statState = StatNeedStatus;

                int rest = records - 1;
                if (rest > MaxQueuedStats) rest = MaxQueuedStats;
                statQueue = new byte[rest * StatRecordBytes];
                statQueueSwap = new int[rest];
                statQueueEvent = new int[rest];     // all EventNone: resumed records carry no event
                for (int k = 0; k < statQueue.Length; k++) statQueue[k] = pending[StatRecordBytes + k];
                for (int i = 0; i < rest; i++) statQueueSwap[i] = -2 - i;   // distinct, never a live swap number
                if (debugLog) Debug.Log("[CloudflareStatsUploader] Resuming " + records + " exact-number record(s) from last session.");
            }
        }

        // A raised dataEpoch means "forget everything and upload again" — normally because the D1
        // table was wiped. VRChat offers no way to delete a PlayerData key, so the bitset is zeroed
        // and the new epoch recorded, which has the same effect.
        int storedEpoch = PlayerData.HasKey(player, EpochKey) ? PlayerData.GetInt(player, EpochKey) : 0;
        if (persistSentBuckets && storedEpoch != dataEpoch)
        {
            for (int i = 0; i < sentBits.Length; i++) sentBits[i] = 0;
            lastSentIndex = -1;
            PlayerData.SetBytes(SentBucketsKey, sentBits);
            // The body memory belongs to the same history: keeping it would stop a re-worn avatar
            // from refilling a wiped table, exactly what the epoch bump is meant to allow.
            bodies = new byte[0];
            bodyIndex = -1;
            bodyResolved = false;
            PlayerData.SetBytes(BodiesKey, bodies);
            PlayerData.SetBytes(BodiesKeyV1, new byte[0]);
            // Names are wiped together with the table, so the confirmed-name cache must go too.
            confirmedHex = "";
            PlayerData.SetString(NameConfirmedKey, "");
            if (nameState == NameConfirmed) nameState = NameNotStarted;
            // A half-sent record belongs to the wiped data too.
            PlayerData.SetBytes(StatPendingKey, new byte[0]);
            PlayerData.SetBytes(StatPendingKeyV1, new byte[0]);
            statState = StatIdle;
            statRecord = null;
            statIsTag = false;
            statHex = "";
            statRecordSwap = -1;
            statQueue = new byte[0];
            statQueueSwap = new int[0];
            statQueueEvent = new int[0];
            statRecordEvent = EventNone;
            exactSentIds = new byte[0];
            PlayerData.SetBytes(ExactSentKey, exactSentIds);
            PlayerData.SetInt(EpochKey, dataEpoch);
            restored = true;
            Debug.Log("[CloudflareStatsUploader] Upload history cleared (epoch " + storedEpoch + " -> " +
                      dataEpoch + "); this avatar will be uploaded again.");
            return;
        }

        if (persistSentBuckets && PlayerData.HasKey(player, SentBucketsKey))
        {
            byte[] stored = PlayerData.GetBytes(player, SentBucketsKey);
            // Same key, so the layout matches. A wrong length can still only mean corruption or a
            // partial write: take what fits and leave the rest clear (worst case is one re-send).
            // OR rather than overwrite: a restore can arrive after RestoreWaitSeconds expired and we
            // already uploaded something this session, and those bits must survive.
            if (stored != null)
            {
                int n = stored.Length < bytes ? stored.Length : bytes;
                for (int i = 0; i < n; i++) sentBits[i] = (byte)(sentBits[i] | stored[i]);
            }
        }

        // Avatar ids whose exact v2 record is already on the server. Ids confirmed this session before
        // the restore arrived are kept as well.
        if (persistSentBuckets && PlayerData.HasKey(player, ExactSentKey))
        {
            byte[] storedIds = PlayerData.GetBytes(player, ExactSentKey);
            byte[] sessionIds = exactSentIds;
            exactSentIds = new byte[0];
            if (storedIds != null)
            {
                int whole = storedIds.Length - storedIds.Length % 2;
                if (whole > MaxExactSentIds * 2) whole = MaxExactSentIds * 2;
                exactSentIds = new byte[whole];
                for (int i = 0; i < whole; i++) exactSentIds[i] = storedIds[i];
            }
            for (int i = 0; i + 1 < sessionIds.Length; i += 2)
                AddExactSent(((int)sessionIds[i] << 8) | (int)sessionIds[i + 1]);
        }
        backfillSwap = -1;      // judge the current avatar again against the restored tables
        attemptedGen = -1;      // ...including a reading already judged before the restore arrived;
                                // the merged bitset still stops a bucket from going out twice

        // Body memory. Bodies recorded this session before the restore arrived are merged into the
        // stored table rather than lost.
        // v1 tables (6-byte records) are widened to v2 with eye 0 and avatar id 0.
        byte[] storedBodies = null;
        bool haveStored = false;
        if (persistSentBuckets && PlayerData.HasKey(player, BodiesKey))
        {
            storedBodies = PlayerData.GetBytes(player, BodiesKey);
            haveStored = true;
        }
        else if (persistSentBuckets && PlayerData.HasKey(player, BodiesKeyV1))
        {
            storedBodies = WidenBodiesV1(PlayerData.GetBytes(player, BodiesKeyV1));
            haveStored = true;
        }
        if (haveStored)
        {
            byte[] session = bodies;
            bodies = new byte[0];
            if (storedBodies != null)
            {
                int whole = storedBodies.Length - storedBodies.Length % BodyRecordSize;
                if (whole > MaxBodies * BodyRecordSize) whole = MaxBodies * BodyRecordSize;
                bodies = new byte[whole];
                for (int i = 0; i < whole; i++) bodies[i] = storedBodies[i];
            }
            for (int r = 0; r + BodyRecordSize <= session.Length; r += BodyRecordSize)
                MergeBody(session[r], session[r + 1], session[r + 2], session[r + 3],
                          (int)session[r + 4], (int)session[r + 5], (int)session[r + 6],
                          ((int)session[r + 7] << 8) | (int)session[r + 8]);
            bodyIndex = -1;
            bodyResolved = false;   // look the current avatar up again against the full table
            SaveBodies();           // writes the v2 key, so a migrated table is read from there next time
        }

        restored = true;
        if (debugLog)
            Debug.Log("[CloudflareStatsUploader] PlayerData restored; " + CountSent() + " bucket(s) already uploaded from this world.");
    }

    /// PlayerData is full (shared budget with every other script in the world). Stop writing, but keep
    /// uploading: layer 2 in D1 still catches repeats.
#if VRC_ENABLE_PLAYER_PERSISTENCE
    public override void OnPlayerDataStorageExceeded(VRCPlayerApi player)
    {
        if (!Utilities.IsValid(player) || !player.isLocal) return;
        storageFull = true;
        if (debugLog)
            Debug.LogWarning("[CloudflareStatsUploader] PlayerData storage exceeded; stopped persisting sent buckets.");
    }
#endif

    private bool AlreadySent(int idx)
    {
        if (idx == lastSentIndex) return true;
        if (!persistSentBuckets || sentBits == null) return false;
        int b = idx >> 3;
        if (b < 0 || b >= sentBits.Length) return false;
        return (sentBits[b] & (1 << (idx & 7))) != 0;
    }

    private void MarkSent(int idx)
    {
        if (!persistSentBuckets || sentBits == null || storageFull) return;
        int b = idx >> 3;
        if (b < 0 || b >= sentBits.Length) return;
        byte bit = (byte)(1 << (idx & 7));
        if ((sentBits[b] & bit) != 0) return;       // already recorded, no need to write again
        sentBits[b] = (byte)(sentBits[b] | bit);
        PlayerData.SetBytes(SentBucketsKey, sentBits);
    }

    private int CountSent()
    {
        if (sentBits == null) return 0;
        int n = 0;
        for (int i = 0; i < sentBits.Length; i++)
            for (int k = 0; k < 8; k++)
                if ((sentBits[i] & (1 << k)) != 0) n++;
        return n;
    }

    private int BucketInt(int value, int[] thresholds)
    {
        int idx = 0;
        for (int i = 1; i < thresholds.Length; i++)
        {
            if (value >= thresholds[i]) idx = i;
            else break;
        }
        return idx;
    }

    private int BucketFloat(float value, float[] thresholds)
    {
        int idx = 0;
        for (int i = 1; i < thresholds.Length; i++)
        {
            if (value >= thresholds[i]) idx = i;
            else break;
        }
        return idx;
    }

    private AvatarVerifyPlayerSync FindLocalAvatarStats()
    {
        if (myAvatar != null) return myAvatar;
        VRCPlayerApi local = Networking.LocalPlayer;
        if (!Utilities.IsValid(local)) return null;
        GameObject[] objs = Networking.GetPlayerObjects(local);
        if (objs == null) return null;
        for (int i = 0; i < objs.Length; i++)
        {
            GameObject go = objs[i];
            if (go == null) continue;
            AvatarVerifyPlayerSync a = go.GetComponent<AvatarVerifyPlayerSync>();
            if (a != null) { myAvatar = a; return a; }
        }
        return null;
    }
}
