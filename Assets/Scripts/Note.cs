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
    private int durationMs;
    private double chartZeroDspTime;
    private double travelSeconds;
    private float laneLength;
    private bool initialized;
    private bool headHit;
    private LongNote longNote;
    private double sustainLength;
    private double remainingSustainSeconds;

    public bool CanBeHit => initialized && !headHit;

    public void Initialize(NoteData data, Transform targetZone, Vector3 startPosition,
        double scheduledChartZeroDspTime, double travelTime)
    {
        lane = data.lane;
        hitZone = targetZone;
        spawnPosition = startPosition;
        hitTimeMs = data.startTimeMs;
        durationMs = data.durationMs;
        chartZeroDspTime = scheduledChartZeroDspTime;
        travelSeconds = travelTime;
        laneLength = Vector3.Distance(startPosition, targetZone.position);
        sustainLength = NotePlaybackTiming.SustainLength(durationMs, laneLength, travelSeconds);
        headHit = false;
        TryGetComponent(out longNote);
        if (longNote != null)
        {
            longNote.SetHeadVisible(true);
            longNote.SetSustainDirection(startPosition - targetZone.position);
        }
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
        // A missed sustain stays alive until its tail has cleared the lane.
        double tailDistancePastHitZone = (progress - 1.0) * laneLength - sustainLength;
        if ((headHit && remainingSustainSeconds <= 0) ||
            tailDistancePastHitZone >= CleanupDistancePastHitZone)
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
        remainingSustainSeconds = NotePlaybackTiming.RemainingSustainSeconds(
            hitTimeMs, durationMs, chartTimeSeconds);

        // After a successful hit, clip the sustain at the hit zone. An early hit
        // still travels to the zone before the body starts shrinking.
        double visibleProgress = headHit ? System.Math.Min(progress, 1.0) : progress;
        transform.position = Vector3.LerpUnclamped(spawnPosition, hitZone.position, (float)visibleProgress);
        if (longNote != null)
        {
            double visibleLength = headHit
                ? remainingSustainSeconds * laneLength / travelSeconds
                : sustainLength;
            longNote.SetSustainHeight((float)visibleLength);
        }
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
        if (!CanBeHit)
        {
            return null;
        }

        RefreshPosition();
        float distance = Vector2.Distance(transform.position, hitZone.position);

        if (distance <= 0.2f)
        {
            ConsumeHead();
            return "Perfect";
        }
        else if (distance <= 0.8f)
        {
            ConsumeHead();
            return "Good";
        }
        else
        {
            return "Miss";
        }
    }

    private void ConsumeHead()
    {
        headHit = true;
        if (durationMs > 0 && longNote != null)
        {
            longNote.SetHeadVisible(false);
            RefreshPosition();
        }
        else
        {
            Destroy(gameObject);
        }
    }
}
