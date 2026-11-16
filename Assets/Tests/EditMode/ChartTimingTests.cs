using NUnit.Framework;

public class ChartTimingTests
{
    private static ChartMetadata Metadata(int resolution, params BpmMarker[] markers)
    {
        return new ChartMetadata
        {
            resolution = resolution,
            bpmMarkers = markers,
            timeSignatureMarkers = new TimeSignatureMarker[0]
        };
    }

    [Test]
    public void TickZeroIsSongStart()
    {
        ChartMetadata metadata = Metadata(192, new BpmMarker { tick = 0, rate = 120000 });

        Assert.That(ChartTiming.TickToMilliseconds(0, metadata), Is.EqualTo(0).Within(0.000001));
    }

    [TestCase(96, 250)]
    [TestCase(192, 500)]
    [TestCase(384, 1000)]
    public void ConstantBpmConvertsTicksToMilliseconds(int tick, double expectedMs)
    {
        ChartMetadata metadata = Metadata(192, new BpmMarker { tick = 0, rate = 120000 });

        Assert.That(ChartTiming.TickToMilliseconds(tick, metadata), Is.EqualTo(expectedMs).Within(0.000001));
    }

    [Test]
    public void BpmMarkerAppliesFromItsExactTick()
    {
        ChartMetadata metadata = Metadata(192,
            new BpmMarker { tick = 0, rate = 120000 },
            new BpmMarker { tick = 192, rate = 60000 });

        Assert.That(ChartTiming.TickToMilliseconds(192, metadata), Is.EqualTo(500).Within(0.000001));
        Assert.That(ChartTiming.TickToMilliseconds(288, metadata), Is.EqualTo(1000).Within(0.000001));
    }

    [Test]
    public void MultipleBpmChangesAccumulateEachSegment()
    {
        ChartMetadata metadata = Metadata(192,
            new BpmMarker { tick = 0, rate = 120000 },
            new BpmMarker { tick = 192, rate = 60000 },
            new BpmMarker { tick = 384, rate = 180000 });

        // One beat at 120 BPM, one at 60 BPM, then half a beat at 180 BPM.
        Assert.That(ChartTiming.TickToMilliseconds(480, metadata),
            Is.EqualTo(500 + 1000 + 1000.0 / 6).Within(0.000001));
    }

    [Test]
    public void SustainAcrossBpmChangeUsesElapsedTimeBetweenItsEndpoints()
    {
        ChartMetadata metadata = Metadata(192,
            new BpmMarker { tick = 0, rate = 120000 },
            new BpmMarker { tick = 192, rate = 60000 });

        double startMs = ChartTiming.TickToMilliseconds(96, metadata);
        double endMs = ChartTiming.TickToMilliseconds(288, metadata);

        Assert.That(startMs, Is.EqualTo(250).Within(0.000001));
        Assert.That(endMs - startMs, Is.EqualTo(750).Within(0.000001));
    }

    [Test]
    public void UsesResolutionAndFractionalBpmRate()
    {
        ChartMetadata metadata = Metadata(480, new BpmMarker { tick = 0, rate = 120500 });

        Assert.That(ChartTiming.TickToMilliseconds(480, metadata),
            Is.EqualTo(60000.0 / 120.5).Within(0.000001));
    }

    [Test]
    public void TimeSignatureDoesNotChangeElapsedTime()
    {
        ChartMetadata metadata = Metadata(192, new BpmMarker { tick = 0, rate = 120000 });
        metadata.timeSignatureMarkers = new[]
        {
            new TimeSignatureMarker { tick = 0, numerator = 3, denominator = 8 },
            new TimeSignatureMarker { tick = 192, numerator = 4, denominator = 4 }
        };

        Assert.That(ChartTiming.TickToMilliseconds(384, metadata), Is.EqualTo(1000).Within(0.000001));
    }
}
