using UnityEngine;
using UnityEngine.InputSystem;
using TMPro;
using UnityEngine.UI;
using System.IO.Ports;
using System.Collections.Generic;
using System;
using System.Text;
using System.Threading;
using System.Linq;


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
    private bool isPlaying;
    private int perfectCount;
    private int goodCount;
    private int missCount;
    private SerialPort serialPort;
    private readonly string PORT = "/dev/cu.usbmodem101";
    private readonly bool[] pressedLanes = {false, false, false, false}; // boolean array size 4
    private Thread serialThread;
    private volatile bool running;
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
        // set up the serialPort
        // start a coroutine running SerialMonitor()
        serialPort = new SerialPort(PORT, 9600) { ReadTimeout = 500 };
        serialPort.Open();
        running = true;
        serialThread = new Thread(SerialMonitor);
        serialThread.IsBackground = true;
        serialThread.Start();
    }

    private void SerialMonitor()
    {
        while (running)
        {
            try
            {
                string[] parts = serialPort.ReadLine().Split(",");
                if (parts.Length != 4)
                {
                    continue;
                }
                for (int i = 0; i < 4; i++)
                {
                    pressedLanes[i] = int.Parse(parts[i]) > 0;
                }
            } catch (TimeoutException) {}
        }
    }

    void Update()
    {
        if (!isPlaying)
        {
            return;
        }

        if (noteSpawner.ChartTimeSeconds >= songPlayback.length)
        {
            ReturnToHome();
            return;
        }

        if (Keyboard.current == null)
        {
            return;
        }
        StringBuilder sb = new StringBuilder();
        for (int i = 0; i <  pressedLanes.Length; i++)
        {
            sb.Append($"{pressedLanes[i]}");
            if (i < pressedLanes.Length-1)
            {
                sb.Append(", ");
            }
        }
        string result = sb.ToString();
        UnityEngine.Debug.Log("Pressed lanes: " + result);

        CheckLanes();
    }

    void CheckLanes()
    {
        // compare the last two states of each lane
        if (Keyboard.current.aKey.wasPressedThisFrame || pressedLanes[0])
        {
            CheckLane(0);
        }
        if (Keyboard.current.sKey.wasPressedThisFrame || pressedLanes[1])
        {
            CheckLane(1);
        }
        if (Keyboard.current.dKey.wasPressedThisFrame || pressedLanes[2])
        {
            CheckLane(2);
        }
        if (Keyboard.current.fKey.wasPressedThisFrame || pressedLanes[3])
        {
            CheckLane(3);
        }
    }
    void CheckLane(int lane)
    {
        var notes = FindObjectsByType<Note>();

        Note closestNote = null;
        float closestDistance = float.MaxValue;

        for (int i = 0; i < notes.Length; i++)
        {
            if (!notes[i].CanBeHit || notes[i].GetLane() != lane)
            {
                continue;
            }

            float distance = notes[i].GetDistanceToTarget();

            if (distance < closestDistance)
            {
                closestDistance = distance;
                closestNote = notes[i];
            }
        }

        if (closestNote == null)
        {
            return;
        }

        string result = closestNote.CheckHit();
        if (result != null)
        {
            ShowResult(result);
        }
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

        CreateMenuText("Title", "EPMR Game", 48, new Vector2(0, 150), new Vector2(600, 90));
        scoreText = CreateMenuText("Results", "", 26, Vector2.zero, new Vector2(560, 130));
        UpdateScoreDisplay();

        GameObject buttonObject = new GameObject("PlayButton", typeof(RectTransform), typeof(Image), typeof(Button));
        buttonObject.transform.SetParent(homeMenu.transform, false);
        RectTransform buttonRect = buttonObject.GetComponent<RectTransform>();
        buttonRect.anchorMin = new Vector2(0.5f, 0.5f);
        buttonRect.anchorMax = new Vector2(0.5f, 0.5f);
        buttonRect.anchoredPosition = new Vector2(0, -130);
        buttonRect.sizeDelta = new Vector2(220, 64);

        Image buttonImage = buttonObject.GetComponent<Image>();
        buttonImage.color = new Color(0.12f, 0.62f, 0.58f, 1f);
        Button playButton = buttonObject.GetComponent<Button>();
        playButton.targetGraphic = buttonImage;
        playButton.onClick.AddListener(StartGame);

        CreateMenuText("PlayLabel", "PLAY", 24, Vector2.zero, new Vector2(220, 64), buttonObject.transform);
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

    void ReturnToHome()
    {
        isPlaying = false;
        songAudioSource.Stop();
        noteSpawner.StopSpawning();
        resultText.gameObject.SetActive(false);
        homeMenu.SetActive(true);
    }

    void OnDestroy()
    {
        running = false;
        serialThread?.Join(1000);
        if (serialPort != null && serialPort.IsOpen) serialPort.Close();
    }
}
