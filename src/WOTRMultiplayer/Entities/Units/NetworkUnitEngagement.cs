namespace WOTRMultiplayer.Entities.Units
{
    public class NetworkUnitEngagement
    {
        public string UnitId { get; set; }

        public int Rounds { get; set; }

        public long? AgeTicks { get; set; }

        internal System.TimeSpan StartAt(System.TimeSpan now, bool exact)
        {
            if (exact && AgeTicks is long age && age >= 0 && age <= now.Ticks &&
                System.Math.Round(System.TimeSpan.FromTicks(age).TotalSeconds / 6) == Rounds)
                return now - System.TimeSpan.FromTicks(age);
            // Preserve the existing correction for old peers and controls.
            return now - System.TimeSpan.FromSeconds(Rounds);
        }
    }
}
