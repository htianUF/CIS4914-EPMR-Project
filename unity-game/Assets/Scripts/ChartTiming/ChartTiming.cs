public struct BpmMarker
{
    public int tick;
    public int rate; // BPM multiplied by 1000, as stored in the chart.
}

public struct TimeSignatureMarker
{
    public int tick;
    public int numerator;
    public int denominator;
}

public struct ChartMetadata
{
    public int resolution;
    public BpmMarker[] bpmMarkers;
    public TimeSignatureMarker[] timeSignatureMarkers;
}

public static class ChartTiming
{
    // Each BPM marker changes the rate starting at its tick. The caller supplies
    // sorted markers with an initial marker at tick zero.
    public static double TickToMilliseconds(int tick, ChartMetadata metadata)
    {
        double milliseconds = 0;
        int previousTick = 0;
        int rate = metadata.bpmMarkers[0].rate;
        foreach (BpmMarker marker in metadata.bpmMarkers)
        {
            if (marker.tick > tick)
            {
                break;
            }

            milliseconds += (marker.tick - previousTick) * 60000000.0 / (rate * (double)metadata.resolution);
            previousTick = marker.tick;
            rate = marker.rate;
        }

        return milliseconds + (tick - previousTick) * 60000000.0 / (rate * (double)metadata.resolution);
    }
}
