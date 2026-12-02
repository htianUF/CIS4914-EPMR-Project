using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using TMPro;
using UnityEngine.UI;
using System.IO.Ports;
using System.Collections.Generic;
using System;
using System.Globalization;
using System.Collections.Concurrent;
using Epmr.Gameplay;
using System.Threading;
using System.Linq;
using System.IO;



public class GameManager : MonoBehaviour
{
    private const double AudioSchedulingLeadSeconds = 0.25;

    public TextMeshProUGUI resultText;
    private NoteSpawner noteSpawner;
    private AudioSource songAudioSource;
    public static Queue<Note.NoteData> songNoteQueue = new Queue<Note.NoteData>();
    public static AudioClip songPlayback;
    private GameObject homeMenu;
    private TextMeshProUGUI scoreText;
    private TextMeshProUGUI uploadStatusText;
    private Button nextButton;
    private Button finishButton;
    private bool isPlaying;
    private int perfectCount;
    private int goodCount;
    private int missCount;
    private const string ControllerHello = "MANOS_MUSICALES_HELLO";
    private const string ControllerIdentity = "MANOS_MUSICALES_CONTROLLER_V1";
    private struct SensorFrame
    {
        public double Time;
        public double[] Values;
    }
    private readonly ConcurrentQueue<SensorFrame> samples = new ConcurrentQueue<SensorFrame>();
    private Thread serialThread;
    private volatile bool running;
    private GameplaySession gameplaySession;
    private double runClockOrigin, chartOrigin, lastSensorTime, lastKeyboardTime;
    private static double Clock => (double)System.Diagnostics.Stopwatch.GetTimestamp() /
        System.Diagnostics.Stopwatch.Frequency;
    void Start()
    {
        resultText.gameObject.SetActive(false);
        noteSpawner = FindAnyObjectByType<NoteSpawner>();
        songAudioSource = GetComponent<AudioSource>();
        if (songAudioSource == null)
        {
            songAudioSource = gameObject.AddComponent<AudioSource>();
        }
        songAudioSource.playOnAwake = false;
        songAudioSource.loop = false;
        songAudioSource.spatialBlend = 0f;
        CreateHomeMenu();
        if (Application.platform == RuntimePlatform.OSXPlayer ||
            Application.platform == RuntimePlatform.OSXEditor)
        {
            running = true;
            serialThread = new Thread(ConnectController) { IsBackground = true };
            serialThread.Start();
        }
        StartGame();
    }

    private void ConnectController()
    {
        try
        {
            // Uno R3 callout ports on macOS; exclude Bluetooth devices.
            foreach (string portName in Directory.GetFiles("/dev", "cu.usbmodem*"))
            {
                if (!running) break;
                try
                {
                    using (var port = new SerialPort(portName, 9600)
                    {
                        ReadTimeout = 500, WriteTimeout = 500, NewLine = "\n"
                    })
                    {
                        port.Open();
                        if (!IdentifyController(port)) continue;
                        SerialMonitor(port);
                        return;
                    }
                }
                catch (Exception exception) when (exception is IOException ||
                    exception is UnauthorizedAccessException || exception is TimeoutException)
                {
                    Debug.LogWarning($"Controller unavailable on {portName}: {exception.Message}");
                }
            }
        }
        catch (IOException exception)
        {
            Debug.LogWarning($"Controller discovery unavailable: {exception.Message}");
        }
        finally
        {
            running = false;
        }
    }

    private bool IdentifyController(SerialPort port)
    {
        // Opening an Uno can reset it. Retry the handshake while it boots.
        double deadline = Clock + 4;
        double nextHello = 0;
        while (running && Clock < deadline)
        {
            if (Clock >= nextHello)
            {
                port.WriteLine(ControllerHello);
                nextHello = Clock + 0.5;
            }
            try
            {
                if (port.ReadLine().Trim() == ControllerIdentity) return true;
            }
            catch (TimeoutException) { }
        }
        return false;
    }

    private void SerialMonitor(SerialPort port)
    {
        while (running)
        {
            string line;
            try
            {
                line = port.ReadLine();
            }
            catch (TimeoutException) { continue; }

            double timestamp = Clock; // Host receipt time; firmware supplies no timestamp.
            string[] parts = line.Split(',');
            if (parts.Length != 4) continue; // Also ignores repeated handshake replies.

            double[] values = new double[4];
            for (int i = 0; i < values.Length; i++)
                if (!double.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out values[i]))
                    values[i] = double.NaN;
            // Keep recent data if the main thread stalls or the results screen is open.
            if (samples.Count >= 2048) samples.TryDequeue(out _);
            samples.Enqueue(new SensorFrame { Time = timestamp, Values = values });
        }
    }

    void Update()
    {
        if (!isPlaying) return;
        double now = Clock - runClockOrigin;
        double songEnd = chartOrigin + songPlayback.length;
        // Keep source selection on the main thread so input cannot change mid-frame.
        while (samples.TryDequeue(out SensorFrame frame))
        {
            double time = frame.Time - runClockOrigin;
            if (time < 0 || time <= lastKeyboardTime) continue;
            if (frame.Values.All(value => double.IsNaN(value) || double.IsInfinity(value))) continue;
            lastSensorTime = time;
            for (int i = 0; i < 4; i++) SampleInput(i, Math.Min(time, songEnd), frame.Values[i]);
        }
        if (now - lastSensorTime > 0.5)
        {
            lastKeyboardTime = Math.Min(now, songEnd);
            var keyboard = Keyboard.current;
            if (keyboard != null)
            {
                bool[] keys = { keyboard.aKey.isPressed, keyboard.sKey.isPressed,
                    keyboard.dKey.isPressed, keyboard.fKey.isPressed };
                for (int i = 0; i < 4; i++) SampleInput(i, Math.Min(now, songEnd), keys[i] ? 1 : 0);
            }
            else for (int i = 0; i < 4; i++) MarkInputUnavailable(i, Math.Min(now, songEnd));
        }
        // Drain timestamped samples before expiring notes or completing the song.
        gameplaySession.Advance(Math.Min(now, songEnd));
        if (now >= songEnd) ReturnToSongSelector();
    }

    private void OnJudged(GameplayNote note, string result)
    {
        if (result != "Miss") noteSpawner.RegisterHit(note.Id);
        ShowResult(result);
    }

    private void OnInputEdge(int lane, bool pressed, double time, long pressId)
    {
        if (!pressed) noteSpawner.ReleaseStrengthMeters(lane);
    }

    private void OnForceSampled(int lane, double force)
    {
        noteSpawner.UpdateStrengthMeters(lane, force, gameplaySession.Session.target_force);
    }

    private void SampleInput(int lane, double time, double reading)
    {
        gameplaySession.Sample(lane, time, reading);
        if (!gameplaySession.IsAvailable(lane)) noteSpawner.ReleaseStrengthMeters(lane);
    }

    private void MarkInputUnavailable(int lane, double time)
    {
        gameplaySession.Unavailable(lane, time);
        if (!gameplaySession.IsAvailable(lane)) noteSpawner.ReleaseStrengthMeters(lane);
    }

    void ShowResult(string result)
    {
        switch (result)
        {
            case "Perfect":
                perfectCount++;
                break;
            case "Good":
                goodCount++;
                break;
            case "Miss":
                missCount++;
                break;
        }

        UpdateScoreDisplay();
        resultText.text = result;
        resultText.gameObject.SetActive(true);
    }

    void UpdateScoreDisplay()
    {
        scoreText.text = $"Perfect: {perfectCount}\nGood: {goodCount}\nMiss: {missCount}";
    }

    void CreateHomeMenu()
    {
        Canvas canvas = resultText.canvas;
        homeMenu = new GameObject("HomeMenu", typeof(RectTransform), typeof(Image));
        homeMenu.transform.SetParent(canvas.transform, false);
        homeMenu.transform.SetAsLastSibling();

        RectTransform menuRect = homeMenu.GetComponent<RectTransform>();
        menuRect.anchorMin = Vector2.zero;
        menuRect.anchorMax = Vector2.one;
        menuRect.offsetMin = Vector2.zero;
        menuRect.offsetMax = Vector2.zero;
        homeMenu.GetComponent<Image>().color = new Color(0.035f, 0.055f, 0.075f, 0.96f);

        CreateMenuText("Title", "Manos Musicales", 48, new Vector2(0, 150), new Vector2(600, 90));
        scoreText = CreateMenuText("Results", "", 26, new Vector2(0, 40), new Vector2(560, 100));
        UpdateScoreDisplay();

        nextButton = CreateMenuButton("NextButton", "Next Song", new Vector2(-125, -130));
        nextButton.onClick.AddListener(() => SceneManager.LoadScene("SongSelector"));

        finishButton = CreateMenuButton("FinishButton", "Finish Session", new Vector2(125, -130));
        finishButton.onClick.AddListener(FinishSession);
        uploadStatusText = CreateMenuText("UploadStatus", "", 20,
            new Vector2(0, -55), new Vector2(560, 80));
    }

    private Button CreateMenuButton(string objectName, string label, Vector2 position)
    {
        GameObject buttonObject = new GameObject(objectName, typeof(RectTransform), typeof(Image), typeof(Button));
        buttonObject.transform.SetParent(homeMenu.transform, false);
        RectTransform buttonRect = buttonObject.GetComponent<RectTransform>();
        buttonRect.anchorMin = new Vector2(0.5f, 0.5f);
        buttonRect.anchorMax = new Vector2(0.5f, 0.5f);
        buttonRect.anchoredPosition = position;
        buttonRect.sizeDelta = new Vector2(220, 64);

        Image buttonImage = buttonObject.GetComponent<Image>();
        buttonImage.color = new Color(0.12f, 0.62f, 0.58f, 1f);
        Button button = buttonObject.GetComponent<Button>();
        button.targetGraphic = buttonImage;

        CreateMenuText(objectName + "Label", label, 24, Vector2.zero, new Vector2(220, 64), buttonObject.transform);
        return button;
    }

    TextMeshProUGUI CreateMenuText(string objectName, string value, float fontSize, Vector2 position, Vector2 size, Transform parent = null)
    {
        GameObject textObject = new GameObject(objectName, typeof(RectTransform), typeof(TextMeshProUGUI));
        textObject.transform.SetParent(parent != null ? parent : homeMenu.transform, false);

        RectTransform textRect = textObject.GetComponent<RectTransform>();
        textRect.anchorMin = new Vector2(0.5f, 0.5f);
        textRect.anchorMax = new Vector2(0.5f, 0.5f);
        textRect.anchoredPosition = position;
        textRect.sizeDelta = size;

        TextMeshProUGUI label = textObject.GetComponent<TextMeshProUGUI>();
        label.font = resultText.font;
        label.text = value;
        label.fontSize = fontSize;
        label.alignment = TextAlignmentOptions.Center;
        label.color = Color.white;
        label.raycastTarget = false;
        return label;
    }

    void StartGame()
    {
        double scheduledChartZeroDspTime;
        if (noteSpawner == null || songNoteQueue == null || songNoteQueue.Count == 0 ||
            songPlayback == null || songPlayback.length <= 0f ||
            !noteSpawner.StartSpawning(songNoteQueue, AudioSchedulingLeadSeconds,
                out scheduledChartZeroDspTime))
        {
            Debug.LogWarning("Cannot start game without a loaded chart, audio clip, and valid note spawner.", this);
            return;
        }

        while (samples.TryDequeue(out _)) { }
        DateTime startedAtUtc = DateTime.UtcNow;
        runClockOrigin = Clock;
        lastSensorTime = double.NegativeInfinity;
        lastKeyboardTime = double.NegativeInfinity;
        chartOrigin = scheduledChartZeroDspTime - AudioSettings.dspTime;
        var chart = new List<GameplayNote>();
        int noteId = 0;
        foreach (Note.NoteData note in songNoteQueue)
            chart.Add(new GameplayNote { Id = noteId++, Lane = note.lane,
                Start = chartOrigin + note.startTimeMs / 1000.0,
                End = chartOrigin + (note.startTimeMs + (double)note.durationMs) / 1000.0 });
        gameplaySession = new GameplaySession(DataManager.CreateSession(startedAtUtc), chart, 4,
            DataManager.difficultySpeed);
        gameplaySession.SongId = DataManager.currentSongId;
        gameplaySession.Judged += OnJudged;
        gameplaySession.InputEdge += OnInputEdge;
        gameplaySession.ForceSampled += OnForceSampled;

        songAudioSource.Stop();
        songAudioSource.clip = songPlayback;
        songAudioSource.PlayScheduled(scheduledChartZeroDspTime);

        perfectCount = 0;
        goodCount = 0;
        missCount = 0;
        UpdateScoreDisplay();
        isPlaying = true;
        resultText.gameObject.SetActive(false);
        homeMenu.SetActive(false);
    }

    void ReturnToSongSelector()
    {
        FinishAnalytics(true);
        isPlaying = false;
        songAudioSource.Stop();
        noteSpawner.StopSpawning();
        resultText.gameObject.SetActive(false);
        homeMenu.SetActive(true);
    }

    private void FinishAnalytics(bool finished)
    {
        if (gameplaySession == null) return;
        double elapsed = Clock - runClockOrigin;
        double end = Math.Min(elapsed, chartOrigin + songPlayback.length);
        double completion = finished ? 100 : Math.Max(0, elapsed - chartOrigin) / songPlayback.length * 100;
        // Keep normal completion callbacks connected so final-window misses reach
        // the results screen. Teardown must avoid callbacks into destroyed UI.
        if (!finished) gameplaySession.Judged -= OnJudged;
        gameplaySession.End(end, completion, noteSpawner.SpawnedCount, finished);
        gameplaySession.Judged -= OnJudged;
        gameplaySession.InputEdge -= OnInputEdge;
        gameplaySession.ForceSampled -= OnForceSampled;
        DataManager.Sessions.Add(gameplaySession);
        gameplaySession = null;

        HashSet<int> playedSongIDs = DataManager.Sessions.Select(session => session.SongId).ToHashSet();
        if (DataManager.playlistSongIds.SetEquals(playedSongIDs))
        {
            nextButton.gameObject.SetActive(false);
            finishButton.GetComponent<RectTransform>().anchoredPosition = new Vector2(0, -130);
        } else
        {
            nextButton.gameObject.SetActive(true);
            finishButton.GetComponent<Image>().color = Color.red;
            finishButton.GetComponent<RectTransform>().anchoredPosition = new Vector2(125, -130);
        }
    }

    private async void FinishSession()
    {
        if (DataManager.IsUploadingAnalytics) return;

        nextButton.interactable = false;
        finishButton.interactable = false;
        uploadStatusText.text = "Saving your progress…";
        string error = await DataManager.UploadAnalytics();
        if (this == null) return;

        if (error == null)
        {
            try
            {
                Directory.Delete(DataManager.tmpDownloadDir, true);
            }
            finally
            {
                SceneManager.LoadScene("Menu");
            }
        }
        else
        {
            uploadStatusText.text = error;
            nextButton.interactable = true;
            finishButton.interactable = true;
        }
    }

    void OnDestroy()
    {
        if (isPlaying) FinishAnalytics(false);
        running = false;
        serialThread?.Join(1000);
        // The worker owns and disposes the port, including during discovery.
    }
}
