using UnityEngine;

public class Note : MonoBehaviour
{
    private const float CleanupDistancePastHitZone = 3f;
    private const int StrengthMeterMinimumDurationMs = 1000;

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
    // The initial press was accepted; a long note may still have sustain remaining.
    private bool hasBeenHit;
    private LongNote longNote;
    private double sustainLength;
    private double remainingSustainSeconds;
    private GameObject strengthMeterPrefab;
    private Transform strengthMeterSpawnPoint;
    private GameObject strengthMeter;

    public int Id { get; private set; }

    public bool CanBeHit => initialized && !hasBeenHit;

    public void Initialize(NoteData data, Transform targetZone, Vector3 startPosition,
        double scheduledChartZeroDspTime, double travelTime, int noteId = 0)
    {
        Id = noteId;
        lane = data.lane;
        hitZone = targetZone;
        spawnPosition = startPosition;
        hitTimeMs = data.startTimeMs;
        durationMs = data.durationMs;
        chartZeroDspTime = scheduledChartZeroDspTime;
        travelSeconds = travelTime;
        laneLength = Vector3.Distance(startPosition, targetZone.position);
        sustainLength = NotePlaybackTiming.SustainLength(durationMs, laneLength, travelSeconds);
        hasBeenHit = false;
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
        if ((hasBeenHit && remainingSustainSeconds <= 0) ||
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
        double visibleProgress = hasBeenHit ? System.Math.Min(progress, 1.0) : progress;
        transform.position = Vector3.LerpUnclamped(spawnPosition, hitZone.position, (float)visibleProgress);
        if (longNote != null)
        {
            double visibleLength = hasBeenHit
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

    // Judgment belongs to GameplaySession and uses the physical sample timestamp.
    public void RegisterHit()
    {
        if (!CanBeHit) return;

        ConsumeHead();
        if (durationMs <= StrengthMeterMinimumDurationMs || longNote == null) return;

        if (strengthMeterPrefab == null || strengthMeterSpawnPoint == null)
        {
            Debug.LogWarning("Cannot create strength meter: prefab or spawn point is missing.", this);
            return;
        }

        strengthMeter = Instantiate(strengthMeterPrefab, strengthMeterSpawnPoint.position,
            Quaternion.identity);
        strengthMeter.SetActive(true);
    }

    public void ConfigureStrengthMeter(GameObject prefab, Transform spawnPoint)
    {
        strengthMeterPrefab = prefab;
        strengthMeterSpawnPoint = spawnPoint;
    }

    public void ReleaseStrengthMeter()
    {
        if (strengthMeter == null) return;

        Destroy(strengthMeter);
        strengthMeter = null;
    }

    public void UpdateStrengthMeter(double force, double targetForce)
    {
        if (strengthMeter != null && strengthMeter.TryGetComponent<StrengthMeter>(out var meter))
            meter.SetForce(force, targetForce);
    }

    private void OnDestroy()
    {
        ReleaseStrengthMeter();
    }

    private void ConsumeHead()
    {
        hasBeenHit = true;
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
