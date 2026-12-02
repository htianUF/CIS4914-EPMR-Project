using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine.UI;
using UnityEngine;
using UnityEngine.Networking;
using TMPro;
using UnityEngine.SceneManagement;
using System.Linq;

public class ButtonSpawner : MonoBehaviour
{
    [SerializeField] private Button buttonPrefab;
    [SerializeField] private Transform buttonList;
    private bool isLoadingSong;
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        if (SongScanning.allSongs == null)
        {
            UnityEngine.Debug.LogWarning("SongScanning.allSongs is null; no song buttons spawned");
            return;
        }

        HashSet<int> playedSongIDs = DataManager.Sessions.Select(session => session.SongId).ToHashSet();
        foreach (SongScanning.SongInfo song in SongScanning.allSongs)
        {
            Button button = Instantiate(buttonPrefab, buttonList);
            button.GetComponentInChildren<TMP_Text>().text = song.displayName;
            if (playedSongIDs.Contains(song.songId))
            {
                Image bg = button.GetComponent<Image>();
                bg.color = new Color(
                    bg.color.r * 0.5f,
                    bg.color.g * 0.5f,
                    bg.color.b * 0.5f,
                    bg.color.a);
                button.interactable = false;
            } else
            {
                button.onClick.AddListener(() => StartCoroutine(LoadSong(song)));
            }
        }
    }

    private IEnumerator LoadSong(SongScanning.SongInfo songInfo)
    {
        if (isLoadingSong)
        {
            yield break;
        }

        isLoadingSong = true;
        DataManager.currentSongId = songInfo.songId;
        Queue<Note.NoteData> notes = null;
        Exception chartError = null;

        try
        {
            string[] chartLines = File.ReadAllLines(songInfo.fileInfo.FullName);
            ChartMetadata metadata = ReadMetadata(chartLines);
            UnityEngine.Debug.Log($"Chart metadata for {songInfo.displayName}: " +
                $"resolution={metadata.resolution}, " +
                $"BPM markers={metadata.bpmMarkers.Length}, " +
                $"time signature markers={metadata.timeSignatureMarkers.Length}", this);
            string difficulty = DataManager.difficulty;
            // MediumSingle is the baseline because it is the easiest difficulty that uses all 4 lanes
            string[] noteLines = null;
            foreach (string difficultyStr in new[] {"Medium", "Hard", "Expert"}) {
                try
                {
                    noteLines = ReadSection(chartLines, $"{difficultyStr}Single");
                    if (noteLines != null) 
                    {
                        break;
                    }
                }
                catch (FormatException exception)
                {
                    Debug.LogWarning(exception.Message, this);
                }
            }
            notes = BuildNoteQueueFromLines(noteLines, metadata, difficulty);
        }
        catch (Exception exception)
        {
            chartError = exception;
        }

        if (chartError != null)
        {
            Debug.LogError($"Could not load chart for {songInfo.displayName}: {chartError}", this);
            isLoadingSong = false;
            yield break;
        }

        AudioClip loadedClip = null;
        yield return LoadAudio(songInfo.playbackFileInfo, clip => loadedClip = clip);
        if (loadedClip == null)
        {
            isLoadingSong = false;
            yield break;
        }

        AudioClip previousClip = GameManager.songPlayback;
        GameManager.songNoteQueue = notes;
        GameManager.songPlayback = loadedClip;
        if (previousClip != null && previousClip != loadedClip)
        {
            Destroy(previousClip);
        }

        SceneManager.LoadScene("Game", LoadSceneMode.Single);
    }

    private IEnumerator LoadAudio(FileInfo playbackFileInfo, Action<AudioClip> onLoaded)
    {
        if (playbackFileInfo == null || !playbackFileInfo.Exists)
        {
            Debug.LogError($"Song audio file is missing: {playbackFileInfo?.FullName ?? "song.ogg"}", this);
            yield break;
        }

        string fileUri = new Uri(playbackFileInfo.FullName).AbsoluteUri;
        using (UnityWebRequest request = UnityWebRequestMultimedia.GetAudioClip(fileUri, AudioType.OGGVORBIS))
        {
            ((DownloadHandlerAudioClip)request.downloadHandler).compressed = true;
            yield return request.SendWebRequest();

            if (request.result != UnityWebRequest.Result.Success)
            {
                Debug.LogError($"Could not load song audio {playbackFileInfo.FullName}: {request.error}", this);
                yield break;
            }

            AudioClip clip = null;
            string decodeError = null;
            try
            {
                clip = DownloadHandlerAudioClip.GetContent(request);
            }
            catch (Exception exception)
            {
                decodeError = exception.Message;
            }

            if (clip == null || clip.length <= 0f)
            {
                Debug.LogError($"Could not decode song audio {playbackFileInfo.FullName}: {decodeError}", this);
                yield break;
            }

            onLoaded(clip);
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

    private static Queue<Note.NoteData> BuildNoteQueueFromLines(string[] lines, ChartMetadata metadata, string difficulty)
    {
        List<(int tick, int lane, int durationTicks)> chartNotes =
            new List<(int tick, int lane, int durationTicks)>();
        var playableTicks = new HashSet<int>();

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

            // We only care about the first 4 lanes for now since our device only has 4 FSR inputs
            if (lane >= 4 || !playableTicks.Add(tick))
            {
                continue;
            }

            chartNotes.Add((tick, lane, durationTicks));
        }

        // I don't know for sure that all notes.chart files have the notes in increasing tick order so we sort it just to be safe
        chartNotes.Sort((a, b) => a.tick.CompareTo(b.tick));
        ThinNotesForDifficulty(chartNotes, difficulty);

        Queue<Note.NoteData> result = new Queue<Note.NoteData>(chartNotes.Count);
        for (int i = 0; i < chartNotes.Count; i++)
        {
            var chartNote = chartNotes[i];
            int durationTicks = chartNote.durationTicks;
            if (i + 1 < chartNotes.Count)
            {
                int ticksUntilNextNote = chartNotes[i + 1].tick - chartNote.tick;
                durationTicks = Math.Min(durationTicks, ticksUntilNextNote);
            }

            int endTick = chartNote.tick + durationTicks;
            double startMs = ChartTiming.TickToMilliseconds(chartNote.tick, metadata);
            double endMs = ChartTiming.TickToMilliseconds(endTick, metadata);
            result.Enqueue(new Note.NoteData
            {
                startTimeMs = (int)Math.Round(startMs),
                lane = chartNote.lane,
                durationMs = (int)Math.Round(endMs) - (int)Math.Round(startMs),
            });
        }

        return result;
    }

    private static void ThinNotesForDifficulty(List<(int tick, int lane, int durationTicks)> notes, string difficulty)
    {
        int groupSize;
        switch (difficulty)
        {
            case "Easy": groupSize = 2; break;
            case "Medium": groupSize = 5; break;
            default: return;
        }

        var laneCounts = new int[4];
        foreach (var note in notes)
            laneCounts[note.lane]++;

        // One removal per group spreads the cuts across the chart. Round a final
        // partial group to the nearest removal, with halves rounded up.
        int kept = 0;
        for (int start = 0; start < notes.Count;)
        {
            int size = Math.Min(groupSize, notes.Count - start);
            int end = start + size;
            int remove = -1;
            if (notes.Count > 1 && size * 2 >= groupSize)
            {
                remove = start;
                for (int i = start + 1; i < end; i++)
                {
                    int lane = notes[i].lane;
                    int bestLane = notes[remove].lane;
                    if (laneCounts[lane] > laneCounts[bestLane] ||
                        (laneCounts[lane] == laneCounts[bestLane] && lane < bestLane))
                        remove = i;
                }
                laneCounts[notes[remove].lane]--;
            }

            for (int i = start; i < end; i++)
                if (i != remove)
                    notes[kept++] = notes[i];

            start = end;
        }
        notes.RemoveRange(kept, notes.Count - kept);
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
