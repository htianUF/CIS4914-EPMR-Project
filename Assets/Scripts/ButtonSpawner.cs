using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine.UI;
using UnityEngine;
using TMPro;

public class ButtonSpawner : MonoBehaviour
{
    public struct BpmMarker
    {
        public int tick;
        // BPM multiplied by 1000, as stored in the chart.
        public int rate;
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

    [SerializeField] private Button buttonPrefab;
    [SerializeField] private Transform buttonList;
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        if (SongScanning.allSongs == null)
        {
            UnityEngine.Debug.LogWarning("SongScanning.allSongs is null; no song buttons spawned");
            return;
        }

        foreach (SongScanning.SongInfo song in SongScanning.allSongs)
        {
            Button button = Instantiate(buttonPrefab, buttonList);
            button.GetComponentInChildren<TMP_Text>().text = song.displayName;
            button.onClick.AddListener(() => LoadSong(song));
        }
    }

    void LoadSong(SongScanning.SongInfo songInfo)
    {
        const string difficulty = "Easy";

        try
        {
            string[] chartLines = File.ReadAllLines(songInfo.fileInfo.FullName);
            ChartMetadata metadata = ReadMetadata(chartLines);
            UnityEngine.Debug.Log($"Chart metadata for {songInfo.displayName}: " +
                $"resolution={metadata.resolution}, " +
                $"BPM markers={metadata.bpmMarkers.Length}, " +
                $"time signature markers={metadata.timeSignatureMarkers.Length}", this);
            string[] noteLines = ReadSection(chartLines, $"{difficulty}Single");
            GameManager.songNoteQueue = BuildNoteQueueFromLines(noteLines, metadata);
        }
        catch (Exception exception)
        {
            Debug.LogError($"Could not load chart for {songInfo.displayName}: {exception}", this);
        }
    }

    private static ChartMetadata ReadMetadata(string[] chartLines)
    {
        string[] songLines = ReadSection(chartLines, "Song");
        string[] syncLines = ReadSection(chartLines, "SyncTrack");
        ChartMetadata metadata = new ChartMetadata();

        foreach (string line in songLines)
        {
            string[] parts = line.Split('=', 2);
            if (parts.Length == 2 && parts[0].Trim() == "Resolution")
            {
                metadata.resolution = ParseInt(parts[1].Trim());
                break;
            }
        }

        if (metadata.resolution <= 0)
        {
            throw new FormatException("[Song] must contain a positive Resolution.");
        }

        List<BpmMarker> bpmMarkers = new List<BpmMarker>();
        List<TimeSignatureMarker> timeSignatureMarkers = new List<TimeSignatureMarker>();
        foreach (string line in syncLines)
        {
            ParseEvent(line, out int tick, out string eventType, out string[] values);
            if (eventType == "B")
            {
                if (values.Length != 1)
                {
                    throw new FormatException($"Invalid BPM marker: {line}");
                }

                int rate = ParseInt(values[0]);
                if (tick < 0 || rate <= 0)
                {
                    throw new FormatException($"Invalid BPM marker: {line}");
                }

                bpmMarkers.Add(new BpmMarker { tick = tick, rate = rate });
            }
            else if (eventType == "TS")
            {
                if (values.Length < 1 || values.Length > 2)
                {
                    throw new FormatException($"Invalid time signature marker: {line}");
                }

                int numerator = ParseInt(values[0]);
                int denominatorPower = values.Length == 2 ? ParseInt(values[1]) : 2;
                if (tick < 0 || numerator <= 0 || denominatorPower < 0 || denominatorPower > 30)
                {
                    throw new FormatException($"Invalid time signature marker: {line}");
                }

                timeSignatureMarkers.Add(new TimeSignatureMarker
                {
                    tick = tick,
                    numerator = numerator,
                    denominator = 1 << denominatorPower
                });
            }
        }

        bpmMarkers.Sort((a, b) => a.tick.CompareTo(b.tick));
        timeSignatureMarkers.Sort((a, b) => a.tick.CompareTo(b.tick));
        if (bpmMarkers.Count == 0 || bpmMarkers[0].tick != 0)
        {
            throw new FormatException("[SyncTrack] needs a BPM marker at tick 0.");
        }

        metadata.bpmMarkers = bpmMarkers.ToArray();
        metadata.timeSignatureMarkers = timeSignatureMarkers.ToArray();
        return metadata;
    }

    private static Queue<Note.NoteData> BuildNoteQueueFromLines(string[] lines, ChartMetadata metadata)
    {
        /*
        List<(int tick, int lane, int durationTicks)> chartNotes =
            new List<(int tick, int lane, int durationTicks)>();

        foreach (string line in lines)
        {
            ParseEvent(line, out int tick, out string eventType, out string[] values);
            if (eventType != "N")
            {
                continue; // Ignore phrases and other non-note events for now.
            }

            if (values.Length != 2)
            {
                throw new FormatException($"Invalid note: {line}");
            }

            int lane = ParseInt(values[0]);
            int durationTicks = ParseInt(values[1]);
            if (tick < 0 || lane < 0 || durationTicks < 0)
            {
                throw new FormatException($"Invalid note: {line}");
            }

            chartNotes.Add((tick, lane, durationTicks));
        }

        chartNotes.Sort((a, b) =>
        {
            int timeOrder = a.tick.CompareTo(b.tick);
            return timeOrder != 0 ? timeOrder : a.lane.CompareTo(b.lane);
        });

        Queue<Note.NoteData> result = new Queue<Note.NoteData>(chartNotes.Count);
        foreach (var chartNote in chartNotes)
        {
            int endTick = checked(chartNote.tick + chartNote.durationTicks);
            double startMs = TickToMilliseconds(chartNote.tick, metadata);
            double endMs = TickToMilliseconds(endTick, metadata);
            result.Enqueue(new Note.NoteData
            {
                startTimeMs = checked((int)Math.Round(startMs)),
                lane = chartNote.lane,
                durationMs = checked((int)Math.Round(endMs - startMs)),
                // Pinch strength is not present in a .chart note event.
                userMaxPinchStrengthLbs = 0
            });
        }

        return result;
        */
        return new Queue<Note.NoteData>();
    }

    private static double TickToMilliseconds(int tick, ChartMetadata metadata)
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

    private static string[] ReadSection(string[] chartLines, string name)
    {
        int index = Array.FindIndex(chartLines, line => line.Trim() == $"[{name}]");
        if (index < 0)
        {
            throw new FormatException($"Chart has no [{name}] section.");
        }

        index++;
        if (index >= chartLines.Length || chartLines[index].Trim() != "{")
        {
            throw new FormatException($"[{name}] has no opening brace.");
        }

        List<string> sectionLines = new List<string>();
        for (index++; index < chartLines.Length; index++)
        {
            string line = chartLines[index].Trim();
            if (line == "}")
            {
                return sectionLines.ToArray();
            }

            if (line.Length > 0)
            {
                sectionLines.Add(line);
            }
        }

        throw new FormatException($"[{name}] has no closing brace.");
    }

    private static void ParseEvent(string line, out int tick, out string eventType, out string[] values)
    {
        string[] sides = line.Split('=', 2);
        if (sides.Length != 2)
        {
            throw new FormatException($"Invalid chart event: {line}");
        }

        tick = ParseInt(sides[0].Trim());
        string[] parts = sides[1].Trim()
            .Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
        {
            throw new FormatException($"Invalid chart event: {line}");
        }

        eventType = parts[0];
        values = new string[parts.Length - 1];
        Array.Copy(parts, 1, values, 0, values.Length);
    }

    private static int ParseInt(string value)
    {
        return int.Parse(value, NumberStyles.Integer, CultureInfo.InvariantCulture);
    }
}
