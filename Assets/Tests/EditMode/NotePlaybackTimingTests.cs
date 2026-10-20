using NUnit.Framework;

public class NotePlaybackTimingTests
{
    [Test]
    public void TickZeroNoteSpawnsAtStartOfPreRollAndHitsAtChartZero()
    {
        const double travelSeconds = 6.0;
        double spawnTime = NotePlaybackTiming.SpawnTimeSeconds(0, travelSeconds);

        Assert.That(spawnTime, Is.EqualTo(-6.0));
        Assert.That(NotePlaybackTiming.Progress(0, spawnTime, travelSeconds), Is.EqualTo(0).Within(0.000001));
        Assert.That(NotePlaybackTiming.Progress(0, 0, travelSeconds), Is.EqualTo(1).Within(0.000001));
    }

    [Test]
    public void BpmConvertedHitTimestampDeterminesArrivalAfterPreRoll()
    {
        ChartMetadata metadata = new ChartMetadata
        {
            resolution = 192,
            bpmMarkers = new[]
            {
                new BpmMarker { tick = 0, rate = 120000 },
                new BpmMarker { tick = 192, rate = 60000 }
            }
        };
        int hitTimeMs = (int)System.Math.Round(ChartTiming.TickToMilliseconds(288, metadata));
        const double travelSeconds = 6.0;

        Assert.That(hitTimeMs, Is.EqualTo(1000));
        Assert.That(NotePlaybackTiming.SpawnTimeSeconds(hitTimeMs, travelSeconds), Is.EqualTo(-5.0));
        Assert.That(NotePlaybackTiming.Progress(hitTimeMs, 1.0, travelSeconds), Is.EqualTo(1).Within(0.000001));
    }

    [Test]
    public void LateFramePlacesNoteAtItsCurrentClockPosition()
    {
        Assert.That(NotePlaybackTiming.Progress(1000, -4.5, 6.0), Is.EqualTo(1.0 / 12.0).Within(0.000001));
    }

    [Test]
    public void ScheduledAudioStartIncludesPreRollAndPreparationLead()
    {
        double chartZeroDspTime = NotePlaybackTiming.ScheduledChartZeroDspTime(100.0, 6.0, 0.25);
        double firstNoteSpawnDspTime = chartZeroDspTime + NotePlaybackTiming.SpawnTimeSeconds(0, 6.0);

        Assert.That(chartZeroDspTime, Is.EqualTo(106.25).Within(0.000001));
        Assert.That(firstNoteSpawnDspTime, Is.EqualTo(100.25).Within(0.000001));
        Assert.That(NotePlaybackTiming.Progress(0, firstNoteSpawnDspTime - chartZeroDspTime, 6.0),
            Is.EqualTo(0).Within(0.000001));
    }

    [TestCase(0, 4.0, 0.0)]
    [TestCase(1, 2.0, 0.006)]
    [TestCase(500, 4.0, 1.5)]
    [TestCase(1000, 4.0, 3.0)]
    [TestCase(500, 2.0, 3.0)]
    [TestCase(3000, 2.0, 18.0)]
    public void SustainLengthMatchesDurationAndLaneSpeed(int durationMs, double travelSeconds,
        double expectedLength)
    {
        Assert.That(NotePlaybackTiming.SustainLength(durationMs, 12.0, travelSeconds),
            Is.EqualTo(expectedLength).Within(0.000001));
    }

    [TestCase(-3.0, 1.0)]
    [TestCase(0.9, 1.0)]
    [TestCase(1.0, 1.0)]
    [TestCase(1.25, 0.75)]
    [TestCase(2.0, 0.0)]
    [TestCase(3.0, 0.0)]
    public void HitSustainShrinksFromScheduledHeadTimeAndStopsAtZero(double chartTimeSeconds,
        double expectedRemaining)
    {
        Assert.That(NotePlaybackTiming.RemainingSustainSeconds(1000, 1000, chartTimeSeconds),
            Is.EqualTo(expectedRemaining).Within(0.000001));
    }

    [Test]
    public void SustainCrossingBpmChangeUsesElapsedTimeForItsLength()
    {
        ChartMetadata metadata = new ChartMetadata
        {
            resolution = 192,
            bpmMarkers = new[]
            {
                new BpmMarker { tick = 0, rate = 120000 },
                new BpmMarker { tick = 192, rate = 60000 }
            }
        };
        double startMs = ChartTiming.TickToMilliseconds(96, metadata);
        double endMs = ChartTiming.TickToMilliseconds(288, metadata);
        int durationMs = (int)System.Math.Round(endMs - startMs);

        Assert.That(durationMs, Is.EqualTo(750));
        Assert.That(NotePlaybackTiming.SustainLength(durationMs, 12.0, 2.0),
            Is.EqualTo(4.5).Within(0.000001));
    }

    [TestCase(2.5, 0.0)]
    [TestCase(2.75, 1.5)]
    [TestCase(3.0, 3.0)]
    public void MissedSustainTailArrivesAtEndTimeBeforeReachingCleanupDistance(
        double chartTimeSeconds, double expectedTailDistance)
    {
        const double laneLength = 12.0;
        const double travelSeconds = 2.0;
        double progress = NotePlaybackTiming.Progress(1000, chartTimeSeconds, travelSeconds);
        double sustainLength = NotePlaybackTiming.SustainLength(1500, laneLength, travelSeconds);
        double tailDistance = (progress - 1.0) * laneLength - sustainLength;

        Assert.That(tailDistance, Is.EqualTo(expectedTailDistance).Within(0.000001));
    }
}
