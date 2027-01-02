namespace NewIEMod.Core
{
    // CombatOnly is a prefab-defined, non-persistent field. A lease remembers the
    // instance's value and relinquishes it when another writer changes our value.
    public sealed class CombatOnlyLease
    {
        public readonly bool Original;
        public bool Owned { get; private set; }
        public bool Released { get; private set; }
        public CombatOnlyLease(bool original) { Original = original; }
        public bool TryApply(bool observed, out bool selected)
        {
            selected = observed;
            if (Released) return false;
            if (Owned)
            {
                if (observed) { Owned = false; Released = true; }
                return false;
            }
            if (observed != Original) { Released = true; return false; }
            if (!Original) return false;
            Owned = true; selected = false; return true;
        }
        public bool TryRestore(bool observed, out bool selected)
        {
            selected = observed;
            bool restore = Owned && !observed;
            if (Owned && observed) Released = true;
            Owned = false;
            if (restore) selected = Original;
            return restore;
        }
    }
}
