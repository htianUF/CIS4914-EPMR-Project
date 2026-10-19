public static class NotePlaybackTiming
{
    /// <summary>Gets when to spawn a note so it reaches the hit zone at its chart timestamp.</summary>
    /// <param name="hitTimeMs">The note's hit time in milliseconds after chart time zero.</param>
    /// <param name="travelSeconds">The time in seconds for a note to cross the lane.</param>
    /// <returns>The spawn time in chart-relative seconds; it can be negative during pre-roll.</returns>
    public static double SpawnTimeSeconds(int hitTimeMs, double travelSeconds)
    {
        return hitTimeMs / 1000.0 - travelSeconds;
    }

    /// <summary>Gets a note's position along its path at the current chart time.</summary>
    /// <param name="hitTimeMs">The note's hit time in milliseconds after chart time zero.</param>
    /// <param name="chartTimeSeconds">The current time in seconds relative to chart time zero; negative during pre-roll.</param>
    /// <param name="travelSeconds">The time in seconds for a note to cross the lane; must be positive.</param>
    /// <returns>Path progress: 0 at spawn, 1 at the hit zone, and greater than 1 after the hit time.</returns>
    public static double Progress(int hitTimeMs, double chartTimeSeconds, double travelSeconds)
    {
        return 1.0 + (chartTimeSeconds - hitTimeMs / 1000.0) / travelSeconds;
    }

    /// <summary>Gets when gameplay ends, ten seconds after the final note's hit time.</summary>
    /// <param name="lastHitTimeMs">The final note's hit time in milliseconds after chart time zero.</param>
    /// <returns>The end time in seconds relative to chart time zero.</returns>
    public static double EndTimeSeconds(int lastHitTimeMs)
    {
        return lastHitTimeMs / 1000.0 + 10.0;
    }
}
