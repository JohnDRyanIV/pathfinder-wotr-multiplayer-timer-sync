namespace TickExperiment
{
    // 13 evenly distributed integer-ms steps per second. The absolute
    // schedule retains the fractional remainder across frame boundaries.
    internal static class ExplorationPace
    {
        internal static int Due(int step) => checked((int)(step * 1000L / 13));
        internal static int Duration(int step) => Due(step+1) - Due(step);
    }
}
