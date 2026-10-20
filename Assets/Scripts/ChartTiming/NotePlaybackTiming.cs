public static class NotePlaybackTiming
{
    /// <summary>Schedules chart time zero after note travel and an audio preparation lead.</summary>
    /// <param name="currentDspTime">The current audio-system time in seconds.</param>
    /// <param name="travelSeconds">The time in seconds for a note to cross the lane.</param>
    /// <param name="schedulingLeadSeconds">Extra seconds before the first note spawns, giving audio time to prepare.</param>
    /// <returns>The audio-system time in seconds when playback and chart time zero begin.</returns>
    public static double ScheduledChartZeroDspTime(double currentDspTime, double travelSeconds,
        double schedulingLeadSeconds)
    {
        return currentDspTime + travelSeconds + schedulingLeadSeconds;
    }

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

    /// <summary>Gets the world distance a note travels during its sustain.</summary>
    public static double SustainLength(int durationMs, double laneLength, double travelSeconds)
    {
        return laneLength / travelSeconds * (durationMs / 1000.0);
    }

    /// <summary>Gets the remaining sustain after the head reaches the hit zone.</summary>
    public static double RemainingSustainSeconds(int hitTimeMs, int durationMs, double chartTimeSeconds)
    {
        double elapsed = System.Math.Max(0, chartTimeSeconds - hitTimeMs / 1000.0);
        return System.Math.Max(0, durationMs / 1000.0 - elapsed);
    }
}
