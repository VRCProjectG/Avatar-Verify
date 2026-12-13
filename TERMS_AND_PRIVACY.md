# Avatar Verify — Terms of Use and Privacy Notice

**Operator:** projectG  
**Applies to:** Avatar Verify Unity/VCC package (`com.projectg.avatar-verify`) and the companion statistics service (`projectg-vrc.com`)

## 1. About Avatar Verify

Avatar Verify helps VRChat world creators check avatar performance against limits they configure. Measurements are approximate estimates and may be incomplete or inaccurate. A result does not prove a player's identity, does not guarantee in-game performance, and does not necessarily indicate whether a player was blocked or bypassed.

## 2. Information Processed When Analytics Is Enabled

When a world creator enables analytics, the service may receive and store:

- **Avatar measurements:** mesh triangles, material counts, estimated VRAM, and bucketed ranges (exact values reflect the highest values observed per avatar record).
- **World & activity records:** World Blueprint ID (`wrld_...`), timestamps, visit counts, avatar switch events, and diagnostic error codes.
- **Optional VRChat display name:** sent only when enabled in the world's analytics configuration and permitted by settings.
- **World configuration metadata:** world verification limits and the Avatar Verify package version synced by the world creator.
- **Connection information:** when requests reach the service, the server receives network connection details including an IP address and derives a salted pseudonymous identifier to group and deduplicate records. Because this identifier can link activity across visits, it is pseudonymous rather than strictly anonymous. Hosting and network providers (such as Cloudflare) may also process connection logs under their own policies.

## 3. How Information Is Used

Information is used to display world statistics, compare avatar measurements against a world's verification limits, troubleshoot errors, and operate the service. World statistics and associated records may be visible on the projectG statistics website.

## 4. World Creator Responsibilities

Before enabling analytics in a VRChat world:

- Review the **Shared Data** switches in the Avatar Verify Control Panel (World Visits, Player Names, and Exact Avatar Stats can be controlled separately).
- Inform players in your world about what data is collected and where it may appear.
- Installing this package or displaying this notice does not by itself establish player consent. World creators are responsible for complying with VRChat's Terms of Service and applicable privacy requirements for their worlds.

## 5. Service Limitations

The service, endpoints, and measurement behavior may change or become unavailable at any time. Do not rely on Avatar Verify measurements as the sole basis for moderation or decisions about a player.

## 6. Contact & Data Requests

For questions, concerns, or data access/deletion requests, contact **projectG** via the official repository:  
https://github.com/VRCProjectG/Avatar-Verify/issues

*Note: Dedicated retention schedules and additional contact channels will be updated here and at https://projectg-vrc.com/vcc/avatar-verify/privacy as projectG finalizes them.*
