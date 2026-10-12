using UnityEngine;

public class NoteSpawner : MonoBehaviour
{
    public GameObject notePrefab;
    public Transform[] spawnPoints;
    public Transform[] hitZones;
    public float spawnInterval = 2f;

    public void StartSpawning()
    {
        if (!IsInvoking(nameof(SpawnNote)))
        {
            InvokeRepeating(nameof(SpawnNote), 1f, spawnInterval);
        }
    }

    public void StopSpawning()
    {
        CancelInvoke(nameof(SpawnNote));

        foreach (Note note in FindObjectsByType<Note>())
        {
            Destroy(note.gameObject);
        }
    }

    void SpawnNote()
    {
        int randomLane = Random.Range(0, spawnPoints.Length);

        GameObject newNote = Instantiate(
            notePrefab, 
            spawnPoints[randomLane].position, 
            Quaternion.identity
        );

        Note note = newNote.GetComponent<Note>();
        note.SetLane(randomLane, hitZones[randomLane]);
    }
}
