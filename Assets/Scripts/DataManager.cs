using UnityEngine;
using System.Collections.Generic;
using Supabase;
using Supabase.Gotrue.Exceptions;
using System;
using System.Threading.Tasks;

public class DataManager : MonoBehaviour
{
    private static string SUPABASE_URL = "https://euuovtonzvkqdvdsfuww.supabase.co";
    private static string SUPABASE_PUBLISHABLE_KEY = "sb_publishable_aIQiEhx2iwXL_uzW5yOB3Q_3tGU9TAB";
    private static SupabaseOptions options = new SupabaseOptions
    {
        AutoRefreshToken = true,
        AutoConnectRealtime = false // Email/password sign-in does not need realtime.
    };

    private static Client supabase = new Client(SUPABASE_URL, SUPABASE_PUBLISHABLE_KEY, options);
    private static Task initializationTask;

    public enum SignInResult
    {
        Success,
        InvalidCredentials,
        ServerError
    }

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
    public static async Task<SignInResult> handleSignIn(string username, string password)
    {
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrEmpty(password))
            return SignInResult.InvalidCredentials;

        try
        {
            // Share initialization between attempts, but allow retry after a failure.
            if (initializationTask == null || initializationTask.IsFaulted || initializationTask.IsCanceled)
                initializationTask = supabase.InitializeAsync();

            await initializationTask;
            // Supabase's password sign-in expects an email address as the username.
            var session = await supabase.Auth.SignIn(username, password);
            return session?.User != null && !string.IsNullOrEmpty(session.AccessToken)
                ? SignInResult.Success
                : SignInResult.ServerError;
        }
        catch (GotrueException exception) when (
            exception.Reason == FailureHint.Reason.UserBadMultiple ||
            exception.Reason == FailureHint.Reason.UserBadPassword ||
            exception.Reason == FailureHint.Reason.UserBadLogin ||
            exception.Reason == FailureHint.Reason.UserBadEmailAddress ||
            exception.Reason == FailureHint.Reason.UserMissingInformation)
        {
            return SignInResult.InvalidCredentials;
        }
        catch (Exception)
        {
            return SignInResult.ServerError;
        }
    }
}
