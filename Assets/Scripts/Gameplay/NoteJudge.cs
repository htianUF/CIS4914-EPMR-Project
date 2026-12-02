using System;
using System.Collections.Generic;

namespace Epmr.Gameplay
{
    internal struct NoteHit
    {
        public GameplayNote Note;
        public double Accuracy;
        public string Result;
    }

    // Authoritative gameplay judgments. Analytics only consumes these decisions.
    internal sealed class NoteJudge
    {
        private readonly List<GameplayNote> notes;
        private readonly HashSet<int> resolved = new HashSet<int>();
        private readonly double speed;
        public NoteJudge(IEnumerable<GameplayNote> chart, double laneSpeed)
        {
            notes = new List<GameplayNote>(chart);
            notes.Sort((a, b) => a.Start.CompareTo(b.Start));
            speed = laneSpeed;
        }
        public NoteHit? Press(int lane, double timestamp)
        {
            GameplayNote? best = null;
            double bestDistance = double.PositiveInfinity;
            foreach (GameplayNote note in notes)
            {
                if (note.Lane != lane || resolved.Contains(note.Id)) continue;
                double distance = Math.Abs(timestamp - note.Start) * speed;
                bool closeEnough;
                if (note.IsLong)
                {
                    closeEnough = timestamp >= (note.Start - 0.2) && timestamp <= note.End;
                } else
                {
                    closeEnough = distance <= 0.8;
                }
                // bool eligible = note.IsLong ? timestamp >= note.Start && timestamp <= note.End : distance <= 0.8;
                if (closeEnough && distance < bestDistance) { best = note; bestDistance = distance; }
            }
            if (!best.HasValue) return null;
            GameplayNote hit = best.Value;
            resolved.Add(hit.Id);
            return new NoteHit { Note = hit, Accuracy = bestDistance, Result = bestDistance <= 0.2 ? "Perfect" : "Good" };
        }
        public IEnumerable<GameplayNote> Expire(double timestamp, bool finish = false)
        {
            foreach (GameplayNote note in notes)
                if (!resolved.Contains(note.Id) && (finish || timestamp > (note.IsLong ? note.End : note.Start + 0.8 / speed)))
                {
                    resolved.Add(note.Id);
                    yield return note;
                }
        }
    }

    internal enum InputTransition
    {
        None,
        Pressed,
        Released
    }

    // The sensor FSM feeds edges to the distinct lane state in GameplaySession.
    internal sealed class FsrInput
    {
        public bool Closed { get; private set; }
        public InputTransition ReadTransition(double reading)
        {
            if (!Closed && reading > GameplaySession.PressThreshold) { Closed = true; return InputTransition.Pressed; }
            if (Closed && reading <= GameplaySession.ReleaseThreshold) { Closed = false; return InputTransition.Released; }
            return InputTransition.None;
        }
        public void Reset() { Closed = false; }
    }
}
