using UnityEngine;

public class Note : MonoBehaviour
{
    private const float CleanupDistancePastHitZone = 3f;

    // Chart times are relative to the start of the song.
    [System.Serializable]
    public struct NoteData
    {
        public int startTimeMs;
        public int lane;
        public int durationMs;
    }

    private Transform hitZone;
    private int lane;
    private Vector3 spawnPosition;
    private int hitTimeMs;
    private double chartZeroDspTime;
    private double travelSeconds;
    private float laneLength;
    private bool initialized;

    public void Initialize(NoteData data, Transform targetZone, Vector3 startPosition,
        double scheduledChartZeroDspTime, double travelTime)
    {
        lane = data.lane;
        hitZone = targetZone;
        spawnPosition = startPosition;
        hitTimeMs = data.startTimeMs;
        chartZeroDspTime = scheduledChartZeroDspTime;
        travelSeconds = travelTime;
        laneLength = Vector3.Distance(startPosition, targetZone.position);
        initialized = true;
        RefreshPosition();
    }

    void Update()
    {
        if (!initialized)
        {
            return;
        }

        double progress = RefreshPosition();
        if ((progress - 1.0) * laneLength >= CleanupDistancePastHitZone)
        {
            Destroy(gameObject);
        }
    }

    private double RefreshPosition()
    {
        if (!initialized)
        {
            return 0;
        }

        double chartTimeSeconds = AudioSettings.dspTime - chartZeroDspTime;
        double progress = NotePlaybackTiming.Progress(hitTimeMs, chartTimeSeconds, travelSeconds);
        transform.position = Vector3.LerpUnclamped(spawnPosition, hitZone.position, (float)progress);
        return progress;
    }

    public float GetDistanceToTarget()
    {
        RefreshPosition();
        return Vector2.Distance(transform.position, hitZone.position);
    }

    public int GetLane()
    {
        return lane;
    }

    public string CheckHit()
    {
        RefreshPosition();
        float distance = Vector2.Distance(transform.position, hitZone.position);

        if (distance <= 0.3f)
        {
            Destroy(gameObject);
            return "Perfect";
        }
        else if (distance <= 0.8f)
        {
            Destroy(gameObject);
            return "Good";
        }
        else
        {
            return "Miss";
        }
    }
}
