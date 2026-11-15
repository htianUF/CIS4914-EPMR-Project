using UnityEngine;
using System.Collections.Generic;

public class DataManager : MonoBehaviour
{
    public static DataManager Instance { get; private set; }
    public static string difficulty;
    public static float difficultySpeed;
    public static float userMaxPinchStrengthLbs;
    public static readonly List<Epmr.Gameplay.GameplaySession> Sessions =
        new List<Epmr.Gameplay.GameplaySession>();

    // Mock configuration only; one song attempt is one analytics session.
    public const double PressThreshold = Epmr.Gameplay.GameplaySession.PressThreshold;
    public const double ReleaseThreshold = Epmr.Gameplay.GameplaySession.ReleaseThreshold;
    public const string MockSessionId = "mock-song-session";
    public const string MockUserId = "mock-user";
    public const string MockPlaylistId = "mock-playlist";
    public const int MockSpeedLevel = 1;
    public const int MockStrengthLevel = 1;
    public const double MockTargetForce = 23.45;

    public static Epmr.Gameplay.SessionRecord CreateMockSession()
    {
        return new Epmr.Gameplay.SessionRecord {
            session_id = MockSessionId, user_id = MockUserId, playlist_id = MockPlaylistId,
            speed_level = MockSpeedLevel, strength_level = MockStrengthLevel,
            unit = "lbs", target_force = MockTargetForce,
            datetime = System.DateTime.UtcNow.ToString("O"),
            created_at = System.DateTime.UtcNow.ToString("O")
        };
    }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
        difficulty = "Easy";
        if (difficulty == "Easy")
        {
            difficultySpeed = 3f;
        } else
        {
            difficultySpeed = 6f;
        }
        userMaxPinchStrengthLbs = 0;
    }

    void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }
    private bool doSignIn(string username, string password)
    {
        return true;
    }
}
