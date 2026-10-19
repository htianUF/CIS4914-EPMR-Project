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
    public void TimerEndsTenSecondsAfterLastHit()
    {
        Assert.That(NotePlaybackTiming.EndTimeSeconds(113376), Is.EqualTo(123.376).Within(0.000001));
    }
}
