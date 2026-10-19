using System.Collections.Generic;
using UnityEngine;

public class NoteSpawner : MonoBehaviour
{
    public GameObject notePrefab;
    public Transform[] spawnPoints;
    public Transform[] hitZones;
    private Queue<Note.NoteData> pendingNotes;
    private readonly List<Note> spawnedNotes = new List<Note>();
    private double chartZeroTime;
    private double travelSeconds;

    public double ChartTimeSeconds => Time.timeAsDouble - chartZeroTime;

    public bool StartSpawning(Queue<Note.NoteData> songNotes)
    {
        if (songNotes == null || songNotes.Count == 0 || DataManager.difficultySpeed <= 0f)
        {
            Debug.LogWarning("Cannot start note spawning: songNotes or speed is invalid.", this);
            return false;
        }

        foreach (Note.NoteData data in songNotes)
        {
            if (data.lane < 0 || data.lane >= spawnPoints.Length)
            {
                Debug.LogWarning($"Cannot start note spawning: lane {data.lane} is out of range.", this);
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
        pendingNotes = new Queue<Note.NoteData>(songNotes);
        
        // Pre-roll to let the first note a travel the distance of the lane before chart time zero, so
        // a note timestamped 0 ms reaches its hit zone at the correct time.
        chartZeroTime = Time.timeAsDouble + travelSeconds;

        SpawnDueNotes();
        return true;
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
            GameObject newNote = Instantiate(notePrefab, spawnPoints[lane].position, Quaternion.identity);
            Note note = newNote.GetComponent<Note>();
            note.Initialize(data, hitZones[lane], spawnPoints[lane].position,
                chartZeroTime, travelSeconds);
            spawnedNotes.Add(note);
        }
    }
}
