using System.Collections.Generic;
using VRC.Udon;
using VRC.Udon.Common.Interfaces;

namespace ProjectG.AvatarVerify.EditorTools
{
    /// <summary>
    /// Editor-only: lists the custom events a creator's UdonBehaviour exposes (UdonSharp or Udon Graph),
    /// so the Events picker can offer them in a dropdown instead of a typed name.
    /// Read-only: it compiles nothing and changes nothing on the creator's behaviour.
    /// Same filter as the SDK's own "SendCustomEvent" node popup: Unity/VRChat built-in events
    /// (they start with "_" + lowercase, e.g. _start, _interact, _onPlayerJoined), variable-change
    /// events, and events that take parameters are left out, because SendCustomEvent cannot call them.
    /// </summary>
    public static class AvatarVerifyEventCatalog
    {
        public const string None = "-";

        /// Custom events of the behaviour, sorted. Empty when the program is missing or not compiled yet.
        public static List<string> GetCustomEvents(UdonBehaviour behaviour)
        {
            var list = new List<string>();
            if (behaviour == null || behaviour.programSource == null) return list;
            AbstractSerializedUdonProgramAsset asset = behaviour.programSource.SerializedProgramAsset;
            if (asset == null) return list;
            IUdonProgram program;
            try { program = asset.RetrieveProgram(); }
            catch { return list; }
            if (program == null || program.EntryPoints == null) return list;
            foreach (string e in program.EntryPoints.GetExportedSymbols())
            {
                if (string.IsNullOrEmpty(e) || IsBuiltIn(e)) continue;
                var meta = asset.GetNetworkCallingMetadata(e);
                if (meta != null && meta.Parameters != null && meta.Parameters.Length > 0) continue;
                if (!list.Contains(e)) list.Add(e);
            }
            list.Sort(System.StringComparer.Ordinal);
            return list;
        }

        /// Events that can drive incoming Avatar Verify controls: all custom events plus
        /// VRChat's Interact() when the behaviour implements _interact.
        public static List<string> GetControlEvents(UdonBehaviour behaviour)
        {
            var list = GetCustomEvents(behaviour);
            if (behaviour == null || behaviour.programSource == null) return list;
            AbstractSerializedUdonProgramAsset asset = behaviour.programSource.SerializedProgramAsset;
            if (asset == null) return list;
            IUdonProgram program;
            try { program = asset.RetrieveProgram(); }
            catch { return list; }
            if (program == null || program.EntryPoints == null) return list;
            foreach (string e in program.EntryPoints.GetExportedSymbols())
            {
                if (e == "_interact" && !list.Contains("Interact"))
                {
                    list.Insert(0, "Interact");
                    break;
                }
            }
            return list;
        }

        /// Public bool variables of the behaviour, sorted (for the Exempt / System control pickers).
        /// UdonSharp internals ("__...") are left out. Empty when the program is missing or not compiled yet.
        public static List<string> GetBoolVariables(UdonBehaviour behaviour)
        {
            var list = new List<string>();
            if (behaviour == null || behaviour.programSource == null) return list;
            AbstractSerializedUdonProgramAsset asset = behaviour.programSource.SerializedProgramAsset;
            if (asset == null) return list;
            IUdonProgram program;
            try { program = asset.RetrieveProgram(); }
            catch { return list; }
            if (program == null || program.SymbolTable == null) return list;
            foreach (string s in program.SymbolTable.GetExportedSymbols())
            {
                if (string.IsNullOrEmpty(s) || s.StartsWith("__")) continue;
                System.Type t;
                try { t = program.SymbolTable.GetSymbolType(s); }
                catch { continue; }
                if (t == typeof(bool) && !list.Contains(s)) list.Add(s);
            }
            list.Sort(System.StringComparer.Ordinal);
            return list;
        }

        /// True when the binding is empty/None or names a bool variable of the behaviour ("!" prefix allowed).
        public static bool HasBoolVariable(UdonBehaviour behaviour, string binding)
        {
            if (string.IsNullOrEmpty(binding) || binding == None) return true;
            string n = binding.Trim();
            if (n.StartsWith("!")) n = n.Substring(1).Trim();
            return GetBoolVariables(behaviour).Contains(n);
        }

        /// True when the behaviour exposes this event (or name is None/empty, meaning "not sent").
        public static bool HasEvent(UdonBehaviour behaviour, string eventName)
        {
            if (string.IsNullOrEmpty(eventName) || eventName == None) return true;
            return GetCustomEvents(behaviour).Contains(eventName.Trim());
        }

        /// Best default for a result: the creator's method with the default name if present, else None.
        public static string SuggestDefault(UdonBehaviour behaviour, string defaultName)
        {
            return HasEvent(behaviour, defaultName) && !string.IsNullOrEmpty(defaultName) ? defaultName : None;
        }

        private static bool IsBuiltIn(string e)
        {
            if (e == "onAnimatorIk") return true;
            return e.Length > 1 && e[0] == '_' && char.IsLower(e[1]);
        }
    }
}
