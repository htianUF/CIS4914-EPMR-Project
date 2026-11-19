using System;
using System.Collections.Generic;

namespace Epmr.Gameplay
{
    [Serializable] public class SessionRecord
    {
        public string session_id, user_id, playlist_id, datetime, created_at;
        public int speed_level, strength_level, total_notes_spawned;
        public int total_notes_pressed, offnote_hits;
        public double completion_percentage;
        public string unit = "lbs";
        public double target_force;
    }
    [Serializable] public class ShortPressRecord
    {
        public int song_id;
        public int press_id, note_id, lane;
        public long physical_press_id;
        public string session_id, user_id;
        public double accuracy, start_time;
    }
    [Serializable] public class LongPressRecord
    {
        public int song_id;
        public int press_id, note_id, lane;
        public long physical_press_id;
        public string session_id, user_id;
        public double start_time, duration, max_force, avg_force;
        public double seconds_sustained_above_target_force;

    }

    public struct GameplayNote
    {
        public int Id, Lane;
        public double Start, End;
        public bool IsLong => End > Start;
    }

    // Plain C# engine: all calls are serialized on the Unity main thread.
    public sealed class GameplaySession
    {
        public const double PressThreshold = 0.6, ReleaseThreshold = 0.3;
        public const double GapTolerance = 0.25;
        public readonly SessionRecord Session;
        public readonly List<ShortPressRecord> ShortPresses = new List<ShortPressRecord>();
        public readonly List<LongPressRecord> LongPresses = new List<LongPressRecord>();
        public event Action<GameplayNote, string> Judged;
        public event Action<int, bool, double, long> InputEdge;
        public event Action<int, double> ForceSampled;
        private sealed class Lane
        {
            public bool Closed, Available = true;
            public readonly FsrInput Input = new FsrInput();
            public double Last = double.NegativeInfinity;
            public long Press;
            public LongPressRecord Hold;
            public double Tail, PreviousTime, PreviousForce, Integral, Covered, Streak;
            public bool HasSample;
        }
        private readonly Lane[] lanes;
        private readonly NoteJudge judge;
        private readonly double target;
        private long pressSequence;
        private int recordSequence;
        private bool ended;
        public int SongId;

        public GameplaySession(SessionRecord session, IEnumerable<GameplayNote> chart, int laneCount,
            double laneSpeed)
        {
            if (laneCount <= 0 || laneSpeed <= 0 || session.target_force < 0)
                throw new ArgumentOutOfRangeException();
            Session = session;
            judge = new NoteJudge(chart, laneSpeed);
            target = session.target_force;
            lanes = new Lane[laneCount];
            for (int i = 0; i < laneCount; i++) lanes[i] = new Lane();
        }

        public bool IsPressed(int lane) => lanes[lane].Closed;
        public bool IsAvailable(int lane) => lanes[lane].Available;

        public void Sample(int laneIndex, double time, double reading, bool valid = true)
        {
            if (ended || laneIndex < 0 || laneIndex >= lanes.Length || !Finite(time)) return;
            Lane lane = lanes[laneIndex];
            // Equal timestamps use first arrival; stale samples cannot change state.
            if (time <= lane.Last) return;
            if (!valid || !Finite(reading) || reading < 0)
            {
                Unavailable(laneIndex, time);
                return;
            }
            AdvanceLane(lane, time);
            lane.Last = time;
            lane.Available = true;
            InputTransition transition = lane.Input.ReadTransition(reading);
            if (transition == InputTransition.Pressed && !lane.Closed)
            {
                lane.Closed = true;
                lane.Press = ++pressSequence;
                Session.total_notes_pressed++;
                InputEdge?.Invoke(laneIndex, true, time, lane.Press);
                Hit(laneIndex, lane, time);
            }
            if (lane.Hold != null) {
                Integrate(lane, time);
                lane.PreviousTime = time; lane.PreviousForce = reading; lane.HasSample = true;
                lane.Hold.max_force = Math.Max(lane.Hold.max_force, reading);
            }
            if (transition == InputTransition.Released && lane.Closed)
            {
                lane.Closed = false;
                InputEdge?.Invoke(laneIndex, false, time, lane.Press);
                FinishHold(lane, time);
            }
            // Publish after hit/release callbacks so visuals reflect this same sample.
            ForceSampled?.Invoke(laneIndex, reading);
        }

        private void Hit(int laneIndex, Lane lane, double time)
        {
            NoteHit? judgment = judge.Press(laneIndex, time);
            if (!judgment.HasValue) { Session.offnote_hits++; return; }
            GameplayNote hit = judgment.Value.Note;
            if (hit.IsLong)
            {
                lane.Tail = hit.End;
                lane.HasSample = false; lane.Integral = lane.Covered = lane.Streak = 0;
                lane.Hold = new LongPressRecord {
                    song_id = SongId, press_id = ++recordSequence, physical_press_id = lane.Press, note_id = hit.Id, lane = laneIndex,
                    session_id = Session.session_id, user_id = Session.user_id,
                    start_time = time
                };
                // A valid long-note onset counts as a hit without timing penalties.
                Judged?.Invoke(hit, judgment.Value.Result);
            }
            else
            {
                ShortPresses.Add(new ShortPressRecord {
                    song_id = SongId, press_id = ++recordSequence, physical_press_id = lane.Press, note_id = hit.Id, lane = laneIndex,
                    session_id = Session.session_id, user_id = Session.user_id,
                    start_time = time, accuracy = judgment.Value.Accuracy
                });
                Judged?.Invoke(hit, judgment.Value.Result);
            }
        }

        public void Advance(double time)
        {
            if (ended || !Finite(time)) return;
            foreach (Lane lane in lanes) AdvanceLane(lane, time);
            foreach (GameplayNote note in judge.Expire(time)) Judged?.Invoke(note, "Miss");
        }
        private void AdvanceLane(Lane lane, double time)
        {
            if (lane.Hold != null && time > lane.Tail)
                FinishHold(lane, lane.Tail);
        }
        public void Unavailable(int laneIndex, double time)
        {
            if (ended || laneIndex < 0 || laneIndex >= lanes.Length || !Finite(time)) return;
            Lane lane = lanes[laneIndex];
            if (time <= lane.Last) return;
            AdvanceLane(lane, time);
            lane.Last = time;
            lane.Available = false;
            lane.Input.Reset();
            lane.Closed = false;
            lane.Hold = null; // Cancellation, never a synthetic release/success.
        }
        public void End(double time, double completionPercentage, int spawnedNotes, bool finished = false)
        {
            if (ended) return;
            Advance(time);
            // Every queued note gets one result at normal completion, even if its
            // judgment window or tail extends beyond the audio boundary.
            if (finished)
                foreach (GameplayNote note in judge.Expire(time, true)) Judged?.Invoke(note, "Miss");
            foreach (Lane lane in lanes)
            {
                if (lane.Hold != null && lane.Tail <= time)
                    FinishHold(lane, lane.Tail);
                lane.Hold = null;
                lane.Input.Reset();
                lane.Closed = false;
            }
            Session.total_notes_spawned = spawnedNotes;
            Session.completion_percentage = Math.Max(0, Math.Min(100, completionPercentage));
            ended = true;
        }
        private void FinishHold(Lane lane, double end)
        {
            LongPressRecord hold = lane.Hold;
            if (hold == null) return;
            hold.duration = end - hold.start_time;
            Integrate(lane, end);
            hold.avg_force = lane.Covered > 0 ? lane.Integral / lane.Covered : 0;
            LongPresses.Add(hold);
            lane.Hold = null;
        }
        private void Integrate(Lane lane, double end)
        {
            if (!lane.HasSample) return;
            double dt = Math.Max(0, end - lane.PreviousTime);
            if (dt > GapTolerance) { lane.Streak = 0; return; }
            lane.Integral += lane.PreviousForce * dt;
            lane.Covered += dt;
            lane.Streak = lane.PreviousForce >= target ? lane.Streak + dt : 0;
            lane.Hold.seconds_sustained_above_target_force = Math.Max(
                lane.Hold.seconds_sustained_above_target_force, lane.Streak);
        }
        private static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
    }
}
