namespace Tyrant.Framework.Core
{
    /// <summary>Only the properties PK overwrites during growth need restoring between full skin applications.</summary>
    public sealed class GrowthLook
    {
        public const string DroopProperty = "_DroopDirection";
        public IridescenceSettings? Strength { get; }
        public float[]? Droop { get; }
        private readonly FurMasks? _masks;
        public (bool Baby, bool Adult)? Fur { get; private set; }

        // Consult mask pixels only when PK actually asks if this skin needs extra fur.
        public (bool Baby, bool Adult) FromSkin((bool Baby, bool Adult) skin)
        {
            Fur ??= AgeLooks.FurAges(_masks, skin);
            return Fur.Value;
        }

        public bool WritesBlock => Droop != null || Strength != null;

        public GrowthLook(MaterialOverride? look)
        {
            _masks = look?.Fur;
            if (_masks?.Age != null || _masks?.Grow == true) Fur = AgeLooks.FurAges(_masks, default);
            if (look == null) return;
            if (AgeLooks.WritesStrength(look.Iridescence)) Strength = look.Iridescence;
            if (look.Settings.TryGetValue(DroopProperty, out var value) && value.Kind == MaterialValueKind.Vector)
                Droop = value.Vector;
        }
    }
}
