using UnityEngine;

public class Note : MonoBehaviour
{
    // Chart times are relative to the start of the song.
    [System.Serializable]
    public struct NoteData
    {
        public int startTimeMs;
        public int lane;
        public int durationMs;
        public int userMaxPinchStrengthLbs;
    }

    public float speed = 3f;
    private Transform hitZone;
    private int lane;

    public void SetLane(int laneNumber, Transform targetZone)
    {
        lane = laneNumber;
        hitZone = targetZone;
    }

    void Update()
    {
        transform.Translate(Vector2.down * speed * Time.deltaTime);
    }

    public float GetDistanceToTarget()
    {
        return Vector2.Distance(transform.position, hitZone.position);
    }

    public int GetLane()
    {
        return lane;
    }

    public string CheckHit()
    {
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
