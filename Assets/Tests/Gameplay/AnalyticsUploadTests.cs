using System;
using System.Collections.Generic;
using System.Text.Json;
using Epmr.Gameplay;
using NUnit.Framework;

public class AnalyticsUploadTests
{
    private static GameplaySession Create()
    {
        var run = new GameplaySession(new SessionRecord {
            session_id = "song-run", user_id = "signed-in-user",
            datetime = "2026-11-16T15:00:00.0000000Z",
            speed_level = 1, strength_level = 1, total_notes = 2,
            completion_percentage = 100, target_force = 20
        }, new GameplayNote[0], 4, 3);
        run.ShortPresses.Add(new ShortPressRecord { lane = 0, start_time = 1.2, accuracy = 0.1 });
        run.LongPresses.Add(new LongPressRecord {
            lane = 3, start_time = 2, duration = 1, max_force = 24, avg_force = 22,
            seconds_sustained_above_target_force = 0.5,
            all_force_points = new List<ForcePoint> { new ForcePoint(2, 20), new ForcePoint(3, 24) }
        });
        return run;
    }

    private static List<AnalyticsSongRun> Prepare(GameplaySession run)
        => AnalyticsUpload.Prepare(new[] { run }, "signed-in-user");

    [Test] public void AcceptsCompleteReceiptsIncludingZeroPressCounts()
    {
        var empty = Create();
        empty.ShortPresses.Clear();
        empty.LongPresses.Clear();
        var songRuns = AnalyticsUpload.Prepare(new[] { Create(), empty }, "signed-in-user");
        string json = "{\"song_runs\":[" +
            "{\"song_run_index\":0,\"session_id\":10,\"short_press_count\":1,\"long_press_count\":1}," +
            "{\"song_run_index\":1,\"session_id\":11,\"short_press_count\":0,\"long_press_count\":0}]}";
        Assert.That(AnalyticsUpload.ReceiptMatches(json, songRuns), Is.True);
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("not json")]
    [TestCase("null")]
    [TestCase("[]")]
    [TestCase("{\"data\":[]}")]
    [TestCase("{\"song_runs\":[]}")]
    [TestCase("{\"song_runs\":[null]}")]
    [TestCase("{\"song_runs\":[{}]}")]
    [TestCase("{\"song_runs\":[{\"song_run_index\":0,\"session_id\":10,\"short_press_count\":\"1\",\"long_press_count\":1}]}")]
    public void RejectsMissingMalformedOrIncompleteReceipts(string json)
    {
        Assert.That(AnalyticsUpload.ReceiptMatches(json, Prepare(Create())), Is.False);
    }

    [TestCase(-1, 10, 1, 1)]
    [TestCase(1, 10, 1, 1)]
    [TestCase(0, 0, 1, 1)]
    [TestCase(0, -1, 1, 1)]
    [TestCase(0, 10, 0, 1)]
    [TestCase(0, 10, 1, 0)]
    public void RejectsMismatchedReceiptValues(int index, int sessionId, int taps, int holds)
    {
        string json = JsonSerializer.Serialize(new AnalyticsReceipt {
            song_runs = new List<SongRunReceipt> { new SongRunReceipt {
                song_run_index = index, session_id = sessionId,
                short_press_count = taps, long_press_count = holds
            } }
        });
        Assert.That(AnalyticsUpload.ReceiptMatches(json, Prepare(Create())), Is.False);
    }

    [Test] public void RejectsDuplicateSessionIdsAndMissingZeroCountFields()
    {
        var songRuns = AnalyticsUpload.Prepare(new[] { Create(), Create() }, "signed-in-user");
        string duplicate = "{\"song_runs\":[" +
            "{\"song_run_index\":0,\"session_id\":10,\"short_press_count\":1,\"long_press_count\":1}," +
            "{\"song_run_index\":1,\"session_id\":10,\"short_press_count\":1,\"long_press_count\":1}]}";
        Assert.That(AnalyticsUpload.ReceiptMatches(duplicate, songRuns), Is.False);
        var empty = Create();
        empty.ShortPresses.Clear();
        empty.LongPresses.Clear();
        Assert.That(AnalyticsUpload.ReceiptMatches(
            "{\"song_runs\":[{\"song_run_index\":0,\"session_id\":10}]}", Prepare(empty)), Is.False);
    }

    [Test] public void SerializesTwoSongRunsWithNestedPressesUsingTheSdkSerializer()
    {
        var songRuns = AnalyticsUpload.Prepare(new[] { Create(), Create() }, "signed-in-user");
        string json = JsonSerializer.Serialize(new Dictionary<string, object> { { "song_runs", songRuns } });
        using (JsonDocument document = JsonDocument.Parse(json))
        {
            JsonElement records = document.RootElement.GetProperty("song_runs");
            Assert.That(records.GetArrayLength(), Is.EqualTo(2));
            foreach (JsonElement songRun in records.EnumerateArray())
            {
                JsonElement session = songRun.GetProperty("session");
                Assert.That(session.GetProperty("datetime").GetString(), Is.EqualTo("2026-11-16T15:00:00.0000000Z"));
                Assert.That(session.GetProperty("speed_level").GetInt32(), Is.EqualTo(1));
                Assert.That(session.GetProperty("strength_level").GetInt32(), Is.EqualTo(1));
                Assert.That(session.GetProperty("total_notes").GetInt32(), Is.EqualTo(2));
                Assert.That(session.GetProperty("completion_percentage").GetDouble(), Is.EqualTo(100));
                JsonElement tap = songRun.GetProperty("short_presses")[0];
                Assert.That(tap.GetProperty("lane").GetInt32(), Is.EqualTo(0));
                Assert.That(tap.GetProperty("start_time").GetDouble(), Is.EqualTo(1.2));
                Assert.That(tap.GetProperty("accuracy").GetDouble(), Is.EqualTo(0.1));
                JsonElement hold = songRun.GetProperty("long_presses")[0];
                Assert.That(hold.GetProperty("lane").GetInt32(), Is.EqualTo(3));
                Assert.That(hold.GetProperty("start_time").GetDouble(), Is.EqualTo(2));
                Assert.That(hold.GetProperty("duration").GetDouble(), Is.EqualTo(1));
                Assert.That(hold.GetProperty("max_force").GetDouble(), Is.EqualTo(24));
                Assert.That(hold.GetProperty("avg_force").GetDouble(), Is.EqualTo(22));
                Assert.That(hold.GetProperty("seconds_sustained_above_target_force").GetDouble(), Is.EqualTo(0.5));
                JsonElement points = hold.GetProperty("all_force_points");
                Assert.That(points.GetArrayLength(), Is.EqualTo(2));
                Assert.That(points[1].GetProperty("timestamp").GetDouble(), Is.EqualTo(3));
                Assert.That(points[1].GetProperty("value").GetDouble(), Is.EqualTo(24));
            }
        }
    }

    [Test] public void PreparedPayloadDoesNotChangeWhenGameplayRecordsChange()
    {
        var run = Create();
        var songRuns = Prepare(run);
        run.ShortPresses[0].accuracy = double.NaN;
        run.LongPresses[0].all_force_points[0].value = double.NaN;
        run.LongPresses.Clear();
        Assert.That(songRuns[0].short_presses[0].accuracy, Is.EqualTo(0.1));
        Assert.That(songRuns[0].long_presses[0].all_force_points[0].value, Is.EqualTo(20));
    }

    [Test] public void PreparesAllSongRunsWithoutChangingOffsetsOrClearingRecords()
    {
        var first = Create();
        var second = Create();
        var runs = new List<GameplaySession> { first, second };
        var songRuns = AnalyticsUpload.Prepare(runs, "signed-in-user");
        Assert.That(songRuns.Count, Is.EqualTo(2));
        Assert.That(songRuns[0].session.datetime, Is.EqualTo(first.Session.datetime));
        Assert.That(songRuns[0].short_presses[0].start_time, Is.EqualTo(1.2));
        Assert.That(songRuns[1].long_presses[0].all_force_points[1].timestamp, Is.EqualTo(3));
        Assert.That(runs.Count, Is.EqualTo(2));
        Assert.That(first.ShortPresses.Count, Is.EqualTo(1));
    }

    [Test] public void AcceptsNoPressesAndPartialCompletion()
    {
        var run = Create();
        run.ShortPresses.Clear();
        run.LongPresses.Clear();
        run.Session.completion_percentage = 25;
        Assert.That(Prepare(run).Count, Is.EqualTo(1));
    }

    [Test] public void RejectsUnsignedOrDifferentUserAndEmptyBatch()
    {
        Assert.Throws<ArgumentException>(() => AnalyticsUpload.Prepare(new[] { Create() }, null));
        Assert.Throws<ArgumentException>(() => AnalyticsUpload.Prepare(new[] { Create() }, "another-user"));
        Assert.Throws<ArgumentException>(() => AnalyticsUpload.Prepare(new GameplaySession[0], "signed-in-user"));
    }

    [TestCase("not a timestamp")]
    [TestCase("")]
    public void RejectsInvalidSessionTimestamp(string datetime)
    {
        var run = Create();
        run.Session.datetime = datetime;
        Assert.Throws<ArgumentException>(() => Prepare(run));
    }

    [TestCase(-1)]
    [TestCase(101)]
    [TestCase(double.NaN)]
    [TestCase(double.PositiveInfinity)]
    public void RejectsInvalidCompletion(double completion)
    {
        var run = Create();
        run.Session.completion_percentage = completion;
        Assert.Throws<ArgumentException>(() => Prepare(run));
    }

    [TestCase("speed_level")]
    [TestCase("strength_level")]
    [TestCase("total_notes")]
    public void RejectsNegativeSessionIntegers(string field)
    {
        var run = Create();
        typeof(SessionRecord).GetField(field).SetValue(run.Session, -1);
        Assert.Throws<ArgumentException>(() => Prepare(run));
    }

    [TestCase("start_time", -1)]
    [TestCase("start_time", double.MaxValue)]
    [TestCase("accuracy", double.NaN)]
    [TestCase("accuracy", double.NegativeInfinity)]
    public void RejectsInvalidShortPressNumbers(string field, double value)
    {
        var run = Create();
        typeof(ShortPressRecord).GetField(field).SetValue(run.ShortPresses[0], value);
        Assert.Throws<ArgumentException>(() => Prepare(run));
    }

    [TestCase("start_time")]
    [TestCase("duration")]
    [TestCase("max_force")]
    [TestCase("avg_force")]
    [TestCase("seconds_sustained_above_target_force")]
    public void RejectsInvalidLongPressNumbers(string field)
    {
        var run = Create();
        typeof(LongPressRecord).GetField(field).SetValue(run.LongPresses[0], double.NaN);
        Assert.Throws<ArgumentException>(() => Prepare(run));
    }

    [TestCase(-1)]
    [TestCase(4)]
    public void RejectsInvalidLaneForBothPressTypes(int lane)
    {
        var run = Create();
        run.ShortPresses[0].lane = lane;
        Assert.Throws<ArgumentException>(() => Prepare(run));
        run = Create();
        run.LongPresses[0].lane = lane;
        Assert.Throws<ArgumentException>(() => Prepare(run));
    }

    [Test] public void RejectsInvalidForcePoints()
    {
        var run = Create();
        run.LongPresses[0].all_force_points[0].value = -1;
        Assert.Throws<ArgumentException>(() => Prepare(run));
        run = Create();
        run.LongPresses[0].all_force_points[0].timestamp = double.PositiveInfinity;
        Assert.Throws<ArgumentException>(() => Prepare(run));
        run = Create();
        run.LongPresses[0].all_force_points = null;
        Assert.Throws<ArgumentException>(() => Prepare(run));
    }
}
