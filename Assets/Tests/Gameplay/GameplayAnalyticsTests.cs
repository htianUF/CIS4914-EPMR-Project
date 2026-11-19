using System.Collections.Generic;
using Epmr.Gameplay;
using NUnit.Framework;

public class GameplayAnalyticsTests
{
    private static GameplayNote Note(int id, double start, double end, int lane = 0)
        => new GameplayNote { Id = id, Lane = lane, Start = start, End = end };
    private static GameplaySession Create(params GameplayNote[] notes)
        => new GameplaySession(new SessionRecord { session_id = "mock", user_id = "user",
            playlist_id = "playlist", speed_level = 1, strength_level = 2,
            datetime = "date", created_at = "created",
            unit = "lbs", target_force = 0.6 }, notes, 4, 3);

    [Test] public void HysteresisAndEqualityProduceExactlyOnePair()
    {
        var game = Create();
        var edges = new List<bool>();
        game.InputEdge += (lane, down, time, id) => edges.Add(down);
        double[] readings = { 0, 0.6, 0.61, 0.61, 0.31, 0.6, 0.3, 0 };
        for (int i = 0; i < readings.Length; i++) game.Sample(0, i * 0.1, readings[i]);
        CollectionAssert.AreEqual(new[] { true, false }, edges);
        Assert.That(game.ShortPresses, Is.Empty);
        Assert.That(game.LongPresses, Is.Empty);
    }

    [Test] public void ForceSamplesFollowHitAndReleaseCallbacksAndPreserveLaneAndReading()
    {
        var game = Create(Note(1, 1, 4, 2));
        var events = new List<string>();
        var lanes = new List<int>();
        var forces = new List<double>();
        game.Judged += (note, result) => events.Add("hit");
        game.InputEdge += (lane, down, time, id) => { if (!down) events.Add("release"); };
        game.ForceSampled += (lane, force) => {
            events.Add("force");
            lanes.Add(lane);
            forces.Add(force);
        };

        game.Sample(2, 1, 3.5);
        game.Sample(2, 1.1, 4.2);
        game.Sample(2, 1.2, 0.2);

        CollectionAssert.AreEqual(new[] { "hit", "force", "force", "release", "force" }, events);
        CollectionAssert.AreEqual(new[] { 2, 2, 2 }, lanes);
        CollectionAssert.AreEqual(new[] { 3.5, 4.2, 0.2 }, forces);
    }

    [Test] public void ForceSamplesIgnoreInvalidStaleDuplicateAndEndedInput()
    {
        var game = Create();
        var forces = new List<double>();
        game.ForceSampled += (lane, force) => forces.Add(force);
        game.Sample(0, 1, 1);
        game.Sample(0, 1, 2);
        game.Sample(0, 0.9, 3);
        game.Sample(0, 1.1, double.NaN);
        game.Sample(0, 1.2, double.PositiveInfinity);
        game.Sample(0, 1.3, -1);
        game.Sample(0, 1.4, 1, false);
        game.Sample(-1, 1.5, 1);
        game.Sample(4, 1.5, 1);
        game.Sample(0, double.NaN, 1);
        game.Sample(1, 0.5, 2); // Timestamps are tracked independently per lane.
        game.Sample(0, 1.5, 3);
        game.End(2, 100, 0);
        game.Sample(0, 3, 4);

        CollectionAssert.AreEqual(new[] { 1.0, 2.0, 3.0 }, forces);
    }
    [Test] public void PhysicalTimeAndLaneArePreservedAndHeldInputDoesNotRepeat()
    {
        var game = Create(Note(1, 5, 5));
        game.Sample(0, 5.08, 1);
        game.Sample(0, 5.1, 1);
        game.Sample(0, 5.08, 1);
        Assert.That(game.ShortPresses.Count, Is.EqualTo(1));
        Assert.That(game.ShortPresses[0].start_time, Is.EqualTo(5.08));
        // Accuracy is distance from the note start: timing error times lane speed (3).
        Assert.That(game.ShortPresses[0].accuracy, Is.EqualTo(0.24).Within(1e-9));
        Assert.That(game.ShortPresses[0].session_id, Is.EqualTo("mock"));
    }
    [Test] public void LateSampleBeforeAdvanceUsesItsOwnJudgmentTime()
    {
        var game = Create(Note(1, 5, 5));
        game.Sample(0, 5.01, 1); // Received/drained on a later render frame.
        game.Advance(5.5);
        Assert.That(game.ShortPresses[0].start_time, Is.EqualTo(5.01));
        Assert.That(game.ShortPresses[0].accuracy, Is.EqualTo(0.03).Within(1e-9));
    }
    [Test] public void MissIsResolvedOnceAndExtraPressesAreNotRecords()
    {
        var game = Create(Note(1, 1, 1));
        int misses = 0;
        game.Judged += (note, result) => { if (result == "Miss") misses++; };
        game.Sample(0, 0, 1);
        game.Advance(2);
        game.Advance(3);
        game.Sample(0, 3.1, 0);
        game.Sample(0, 3.2, 1);
        Assert.That(misses, Is.EqualTo(1));
        Assert.That(game.ShortPresses, Is.Empty);
    }
    [Test] public void LongPressMayStartLateAndEarlyReleaseRemainsEligible()
    {
        var game = Create(Note(1, 1, 2));
        game.Sample(0, 1.5, 0.8);
        game.Sample(0, 1.6, 0.9);
        game.Sample(0, 1.7, 0.3);
        var record = game.LongPresses[0];
        Assert.That(record.start_time, Is.EqualTo(1.5));
        Assert.That(record.duration, Is.EqualTo(0.2).Within(1e-9));
        Assert.That(record.max_force, Is.EqualTo(0.9));
        Assert.That(record.avg_force, Is.EqualTo(0.85).Within(1e-9));
        Assert.That(game.ShortPresses, Is.Empty);
    }
    [Test] public void LongPressWindowIncludesBothEndpoints()
    {
        foreach (double time in new[] { 0.0, 1.0 })
        {
            var game = Create(Note(1, 0, 1));
            game.Sample(0, time, 1);
            game.Advance(1.1);
            Assert.That(game.LongPresses.Count, Is.EqualTo(1));
            Assert.That(game.LongPresses[0].start_time, Is.EqualTo(time));
        }
    }
    [Test] public void PressBeforeLongStartDoesNotBecomeHitWhileHeld()
    {
        var game = Create(Note(1, 1, 2));
        game.Sample(0, 0.99, 1); // Pressing early must not trigger the note when held past its start.
        game.Sample(0, 1.1, 1);
        game.Advance(3);
        Assert.That(game.LongPresses, Is.Empty);
    }
    [TestCase(0.2)]
    [TestCase(0.75)]
    [TestCase(0.99)]
    public void EarlyLongPressIsRejectedAndCanBeRetriedAtStart(double earlyTime)
    {
        var game = Create(Note(1, 1, 2));
        var results = new List<string>();
        game.Judged += (note, result) => results.Add(result);
        game.Sample(0, earlyTime, 1);
        Assert.That(results, Is.Empty);
        game.Sample(0, (earlyTime + 1) / 2, 0);
        game.Sample(0, 1, 1);
        CollectionAssert.AreEqual(new[] { "Perfect" }, results);
        game.Sample(0, 1.1, 1);
        game.Advance(3);
        Assert.That(game.LongPresses.Count, Is.EqualTo(1));
        Assert.That(game.LongPresses[0].start_time, Is.EqualTo(1));
        Assert.That(results.Count, Is.EqualTo(1));
    }
    [Test] public void PressAfterLongTailIsRejected()
    {
        var game = Create(Note(1, 1, 2));
        game.Sample(0, 2.01, 1);
        game.Advance(3);
        Assert.That(game.LongPresses, Is.Empty);
    }
    [Test] public void TailClipsTraceAndDoesNotRequireRelease()
    {
        var game = Create(Note(1, 1, 1.2));
        game.Sample(0, 1, 0.8);
        game.Sample(0, 1.1, 1);
        game.Sample(0, 1.3, 10);
        var record = game.LongPresses[0];
        Assert.That(record.duration, Is.EqualTo(0.2).Within(1e-9));
        Assert.That(record.max_force, Is.EqualTo(1));
        Assert.That(game.IsPressed(0), Is.True);
    }
    [Test] public void IrregularSamplesUseTimeWeightingAndLongestContinuousTargetTime()
    {
        var game = Create(Note(1, 0, 2));
        game.Sample(0, 0, 1);
        game.Sample(0, 0.2, 0.5);
        game.Sample(0, 0.3, 0.6);
        game.Sample(0, 0.5, 0.8);
        game.Sample(0, 0.7, 0.3);
        var record = game.LongPresses[0];
        Assert.That(record.avg_force, Is.EqualTo((0.2 + 0.05 + 0.12 + 0.16) / 0.7).Within(1e-9));
        Assert.That(record.seconds_sustained_above_target_force, Is.EqualTo(0.4).Within(1e-9));
    }
    [Test] public void GapBreaksSustainedTimeAndDoesNotInferForce()
    {
        var game = Create(Note(1, 0, 2));
        game.Sample(0, 0, 1);
        game.Sample(0, 0.1, 1);
        game.Sample(0, 0.8, 1);
        game.Sample(0, 0.9, 0);
        var record = game.LongPresses[0];
        Assert.That(record.avg_force, Is.EqualTo(1).Within(1e-9));
        Assert.That(record.seconds_sustained_above_target_force, Is.EqualTo(0.1).Within(1e-9));
    }
    [Test] public void SimultaneousLanesHaveIndependentTraces()
    {
        var game = Create(Note(1, 0, 1, 0), Note(2, 0, 1, 1));
        game.Sample(0, 0, 1);
        game.Sample(1, 0, 2);
        game.Sample(0, 0.1, 0);
        Assert.That(game.IsPressed(1), Is.True);
        game.Sample(1, 0.2, 0);
        Assert.That(game.LongPresses[0].max_force, Is.EqualTo(1));
        Assert.That(game.LongPresses[1].max_force, Is.EqualTo(2));
        Assert.That(game.LongPresses[1].lane, Is.EqualTo(1));
    }
    [Test] public void InvalidInputCancelsWithoutFabricatingReleaseAndCanRecover()
    {
        var game = Create(Note(1, 0, 1), Note(2, 2, 2));
        int edges = 0;
        game.InputEdge += (lane, down, time, id) => edges++;
        game.Sample(0, 0, 1);
        game.Sample(0, 0.1, double.NaN);
        Assert.That(game.IsAvailable(0), Is.False);
        Assert.That(game.IsPressed(0), Is.False);
        Assert.That(edges, Is.EqualTo(1));
        game.Sample(0, 2, 1);
        Assert.That(game.IsAvailable(0), Is.True);
        Assert.That(game.ShortPresses.Count, Is.EqualTo(1));
        Assert.That(game.LongPresses, Is.Empty);
    }
    [Test] public void StaleAndDuplicateSamplesCannotReleaseOrInflateTrace()
    {
        var game = Create(Note(1, 0, 1));
        game.Sample(0, 0, 1);
        game.Sample(0, 0, 0);
        game.Sample(0, -1, 0);
        Assert.That(game.IsPressed(0), Is.True);
        game.Sample(0, 0.1, 0);
    }
    [Test] public void InterruptedSessionDiscardsOutstandingHoldAndPreservesMetadata()
    {
        var game = Create(Note(1, 0, 2));
        game.Sample(0, 0, 1);
        game.End(0.1, 25, 1);
        game.End(2, 100, 99);
        game.Sample(0, 3, 0);
        Assert.That(game.LongPresses, Is.Empty);
        Assert.That(game.Session.completion_percentage, Is.EqualTo(25));
        Assert.That(game.Session.total_notes_spawned, Is.EqualTo(1));
        Assert.That(game.Session.playlist_id, Is.EqualTo("playlist"));
        Assert.That(game.Session.speed_level, Is.EqualTo(1));
        Assert.That(game.Session.strength_level, Is.EqualTo(2));
        Assert.That(game.Session.datetime, Is.EqualTo("date"));
        Assert.That(game.Session.created_at, Is.EqualTo("created"));
    }
    [Test] public void RepressCannotDuplicateAnAcceptedNote()
    {
        var game = Create(Note(1, 1, 1));
        game.Sample(0, 1, 1);
        game.Sample(0, 1.01, 0);
        game.Sample(0, 1.02, 1);
        Assert.That(game.ShortPresses.Count, Is.EqualTo(1));
        Assert.That(game.ShortPresses[0].physical_press_id, Is.EqualTo(1));
    }
    [Test] public void ReleaseExactlyAtTailClipsDurationAndIncludesBoundarySample()
    {
        var game = Create(Note(1, 1, 1.2));
        game.Sample(0, 1, 1);
        game.Sample(0, 1.2, 0.3);
        Assert.That(game.LongPresses[0].duration, Is.EqualTo(0.2).Within(1e-9));
    }
    [Test] public void GapToleranceEqualityRemainsCovered()
    {
        var game = Create(Note(1, 0, 1));
        game.Sample(0, 0, 1);
        game.Sample(0, 0.25, 0);
        Assert.That(game.LongPresses[0].avg_force, Is.EqualTo(1));
        Assert.That(game.LongPresses[0].seconds_sustained_above_target_force, Is.EqualTo(0.25));
    }
    [Test] public void UnplayedMixedChartCountsEveryShortAndLongNoteOnce()
    {
        // Same short/long distribution as the playable Linkin Park Easy chart.
        var chart = new List<GameplayNote>();
        for (int i = 0; i < 312; i++)
            chart.Add(Note(i, i, i < 46 ? i : i + 2, i % 4));
        var game = Create(chart.ToArray());
        int misses = 0;
        game.Judged += (note, result) => {
            Assert.That(result, Is.EqualTo("Miss"));
            misses++;
        };
        game.Advance(100);
        game.Advance(200);
        game.End(312, 100, chart.Count, finished: true);
        game.End(312, 100, chart.Count, finished: true);
        Assert.That(misses, Is.EqualTo(chart.Count));
        Assert.That(game.ShortPresses, Is.Empty);
        Assert.That(game.LongPresses, Is.Empty);
    }
    [Test] public void FinalOutcomesSumToQueueLengthIncludingLateLongHitAndUnfinishedWindows()
    {
        var chart = new[] { Note(1, 1, 1), Note(2, 2, 2), Note(3, 3, 4),
            Note(4, 5, 10), Note(5, 7, 7) };
        var game = Create(chart);
        int perfect = 0, good = 0, miss = 0;
        game.Judged += (note, result) => {
            switch (result)
            {
                case "Perfect": perfect++; break;
                case "Good": good++; break;
                case "Miss": miss++; break;
                default: Assert.Fail("Uncounted note result: " + result); break;
            }
        };
        game.Sample(0, 1.1, 1);
        game.Sample(0, 1.2, 0);
        game.Sample(0, 2, 1);
        game.Sample(0, 2.1, 0);
        game.Sample(0, 3.9, 1); // Late accepted long-note onset counts as Good.
        game.Sample(0, 3.95, 0);
        game.End(6, 100, chart.Length, finished: true);
        Assert.That(perfect, Is.EqualTo(1));
        Assert.That(good, Is.EqualTo(2));
        Assert.That(miss, Is.EqualTo(2));
        Assert.That(perfect + good + miss, Is.EqualTo(chart.Length));
        Assert.That(game.ShortPresses.Count, Is.EqualTo(2));
        Assert.That(game.LongPresses.Count, Is.EqualTo(1));
    }
    [Test] public void InterruptionDoesNotResolveFutureNotesAsMisses()
    {
        var game = Create(Note(1, 10, 10));
        int judgments = 0;
        game.Judged += (note, result) => judgments++;
        game.End(1, 10, 0);
        Assert.That(judgments, Is.EqualTo(0));
    }
    [Test] public void SessionForceTargetControlsSustainedMetric()
    {
        var game = new GameplaySession(new SessionRecord { unit = "test_unit", target_force = 0.9 },
            new[] { Note(1, 0, 1) }, 4, 3);
        game.Sample(0, 0, 0.8);
        game.Sample(0, 0.1, 1);
        game.Sample(0, 0.2, 0);
        Assert.That(game.Session.unit, Is.EqualTo("test_unit"));
        Assert.That(game.Session.target_force, Is.EqualTo(0.9));
        Assert.That(game.LongPresses[0].seconds_sustained_above_target_force,
            Is.EqualTo(0.1).Within(1e-9));
    }
    [NUnit.Framework.Test]
    public void PhysicalPressCountIncludesUnmatchedEdgesButNotHeldSamples()
    {
        var summary = new Epmr.Gameplay.SessionRecord { target_force = 1 };
        var game = new Epmr.Gameplay.GameplaySession(summary,
            new Epmr.Gameplay.GameplayNote[0], 4, 4);
        game.Sample(0, 1, 2);
        game.Sample(0, 1.1, 2);
        game.Sample(0, 1.2, 0);
        game.Sample(0, 1.3, 2);
        NUnit.Framework.Assert.That(summary.total_notes_pressed, NUnit.Framework.Is.EqualTo(2));
        NUnit.Framework.Assert.That(summary.offnote_hits, NUnit.Framework.Is.EqualTo(2));
        NUnit.Framework.Assert.That(game.ShortPresses.Count + game.LongPresses.Count, NUnit.Framework.Is.Zero);
    }
}
