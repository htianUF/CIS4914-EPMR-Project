using UnityEngine;

public class DataManager : MonoBehaviour
{
    public static DataManager Instance { get; private set; }
    public static string difficulty;
    public static float difficultySpeed;
    public static float userMaxPinchStrengthLbs;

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
}
