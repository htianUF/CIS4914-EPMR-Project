using System.Collections.Generic;
using UnityEngine;

public class NoteSpawner : MonoBehaviour
{
    public GameObject notePrefab;
    public GameObject longNotePrefab;
    public GameObject strengthMeterPrefab;
    public Transform[] spawnPoints;
    public Transform[] hitZones;
    public Transform strengthMeterSpawnPoint;
    private Queue<Note.NoteData> pendingNotes;
    private readonly List<Note> spawnedNotes = new List<Note>();
    private double chartZeroDspTime;
    private double travelSeconds;

    public int SpawnedCount { get; private set; }

    public double ChartTimeSeconds => AudioSettings.dspTime - chartZeroDspTime;

    public bool StartSpawning(Queue<Note.NoteData> songNotes, double schedulingLeadSeconds,
        out double scheduledChartZeroDspTime)
    {
        scheduledChartZeroDspTime = 0;
        if (songNotes == null || songNotes.Count == 0 || DataManager.difficultySpeed <= 0f)
        {
            Debug.LogWarning("Cannot start note spawning: songNotes or speed is invalid.", this);
            return false;
        }

        foreach (Note.NoteData data in songNotes)
        {
            if (data.lane < 0 || data.lane >= spawnPoints.Length || data.lane >= hitZones.Length)
            {
                Debug.LogWarning($"Cannot start note spawning: lane {data.lane} is out of range.", this);
                return false;
            }

            GameObject prefab = data.durationMs > 0 ? longNotePrefab : notePrefab;
            if (prefab == null || !prefab.activeSelf || !prefab.TryGetComponent<Note>(out _))
            {
                Debug.LogWarning("Cannot start note spawning: each note prefab must be active and have a Note component.", this);
                return false;
            }

            if (data.durationMs > 0 &&
                (!prefab.TryGetComponent<LongNote>(out var sustain) || !sustain.IsConfigured))
            {
                Debug.LogWarning("Cannot start note spawning: long-note prefab needs a configured LongNote component.", this);
                return false;
            }
        }

        travelSeconds = Vector3.Distance(spawnPoints[0].position, hitZones[0].position) /
            DataManager.difficultySpeed;
        if (travelSeconds <= 0)
        {
            Debug.LogWarning("Cannot start note spawning: lane length must be positive.", this);
            return false;
        }

        StopSpawning();
        SpawnedCount = 0;
        pendingNotes = new Queue<Note.NoteData>(songNotes);

        // Pre-roll that lets a note travel the lane before chart time zero, so
        // a note timestamped 0 ms reaches its hit zone at the correct time.
        chartZeroDspTime = NotePlaybackTiming.ScheduledChartZeroDspTime(
            AudioSettings.dspTime, travelSeconds, schedulingLeadSeconds);
        scheduledChartZeroDspTime = chartZeroDspTime;

        SpawnDueNotes();
        return true;
    }

    public void RegisterHit(int noteId)
    {
        foreach (Note note in spawnedNotes)
            if (note != null && note.Id == noteId) { note.RegisterHit(); return; }
    }

    public void StopSpawning()
    {
        pendingNotes = null;

        foreach (Note note in spawnedNotes)
        {
            if (note != null)
            {
                Destroy(note.gameObject);
            }
        }

        spawnedNotes.Clear();
    }

    public void ReleaseStrengthMeters(int lane)
    {
        foreach (Note note in spawnedNotes)
            if (note != null && note.GetLane() == lane) note.ReleaseStrengthMeter();
    }

    public void UpdateStrengthMeters(int lane, double force, double targetForce)
    {
        foreach (Note note in spawnedNotes)
            if (note != null && note.GetLane() == lane) note.UpdateStrengthMeter(force, targetForce);
    }

    void Update()
    {
        SpawnDueNotes();
    }

    private void SpawnDueNotes()
    {
        if (pendingNotes == null)
        {
            return;
        }

        double chartTime = ChartTimeSeconds;
        while (pendingNotes.Count > 0 &&
            NotePlaybackTiming.SpawnTimeSeconds(pendingNotes.Peek().startTimeMs, travelSeconds) <= chartTime)
        {
            Note.NoteData data = pendingNotes.Dequeue();
            int lane = data.lane;
            GameObject prefab = data.durationMs > 0 ? longNotePrefab : notePrefab;
            GameObject newNote = Instantiate(prefab, spawnPoints[lane].position, Quaternion.identity);
            Note note = newNote.GetComponent<Note>();
            note.Initialize(data, hitZones[lane], spawnPoints[lane].position,
                chartZeroDspTime, travelSeconds, SpawnedCount++);
            note.ConfigureStrengthMeter(strengthMeterPrefab, strengthMeterSpawnPoint);
            spawnedNotes.Add(note);
        }
    }
}
