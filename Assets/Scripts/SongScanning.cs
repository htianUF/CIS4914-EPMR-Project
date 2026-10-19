// Attributions: https://github.com/bodhid/GuitarHeroUnity
// TODO: add unit tests for LoadSetlist and reading song data
using System.Collections.Generic;
using System.Collections;
using UnityEngine;
using System.IO;
using UnityEngine.SceneManagement;
using System.Threading;
using System.Text;

public class SongScanning : MonoBehaviour
{
    public static List<SongInfo> allSongs;
    private List <SongInfo> songs = null;
    System.Object lockObject = new object();
    private string setlist = "Setlist1";
    private string setlistPath; // resolved on the main thread

    // [System.Serializable]
    public class SongInfo
    {
        public FileInfo fileInfo;
        public FileInfo playbackFileInfo;
        public string artist, name, displayArtist, displayName;
    }

    void Start()
    {
        Application.backgroundLoadingPriority = UnityEngine.ThreadPriority.Low;
        setlistPath = Path.Combine(Application.dataPath, "..", "Setlists", setlist);
        StartCoroutine(ScanAndContinue());
    }

    private IEnumerator ScanAndContinue()
    {
        // AsyncOperation asyncLoad = SceneManager.LoadSceneAsync("Game", LoadSceneMode.Single);
        AsyncOperation asyncLoad = SceneManager.LoadSceneAsync("SongSelector", LoadSceneMode.Single);
        asyncLoad.allowSceneActivation = false;
        Thread thread = new Thread(LoadSetlist);
        thread.IsBackground = true;
        thread.Start();
        while (true)
        {
            yield return null;
            // did we finish loading the setlist?
            lock (lockObject)
            {
                if (songs != null)
                {
                    StringBuilder sb = new StringBuilder();
                    for (int i = 0; i < songs.Count; i++)
                    {
                        sb.Append($"[{songs[i].artist}, {songs[i].name}]");
                        if (i < songs.Count-1)
                        {
                            sb.Append(", ");
                        }
                    }
                    string result = sb.ToString();
                    UnityEngine.Debug.Log("Found songs: " + result);
                    break;
                }
            }
        }
        // thread.Abort();
        allSongs = songs;
        while (asyncLoad.progress < 0.9f)
        {
			UnityEngine.Debug.Log("Still loading scene: " + asyncLoad.progress);
			yield return null;
		}
        asyncLoad.allowSceneActivation = true;
        yield return asyncLoad;
    }

    private void LoadSetlist()
    {
        List<SongInfo> found = new List<SongInfo>();
        DirectoryInfo setlistDir = new DirectoryInfo(setlistPath);
        if (setlistDir.Exists)
        {
            // ScanForSongs()
            foreach (DirectoryInfo songDir in setlistDir.GetDirectories())
            {
                FileInfo chart = new FileInfo(Path.Combine(songDir.FullName, "notes.chart"));
                if (!chart.Exists) {
                    Debug.Log(songDir.FullName + " did not have notes.chart");
                    continue;
                }

                SongInfo info = new SongInfo
                {
                    fileInfo = chart,
                    playbackFileInfo = new FileInfo(Path.Combine(songDir.FullName, "song.ogg"))
                };
                ReadSongMetadata(songDir, info);
                found.Add(info);
            }
        }
        else
        {
            Debug.LogWarning("Setlist folder not found: " + setlistPath);
            throw new System.InvalidOperationException("The setlist folder was not found: " + setlistPath); // TODO: will the main app catch an error thrown on a thread?
        }

        lock (lockObject)
        {
            songs = found;
        }
    }

    private void ReadSongMetadata(DirectoryInfo songDir, SongInfo info)
    {
        FileInfo ini = null;
        foreach (FileInfo f in songDir.GetFiles())
        {
            if (f.Name == "song.ini")
            {
                ini = f;
                break;
            }
        }
        string[] lines = File.ReadAllLines(ini.FullName);
        for (int i = 0; i < lines.Length; ++i)
		{
			if (lines[i].StartsWith("name")) info.name = lines[i].Split("="[0])[1].Trim();
			if (lines[i].StartsWith("artist")) info.artist = lines[i].Split("="[0])[1].Trim();
		}
		info.displayArtist = info.artist + " - " + info.name;
		info.displayName = info.name + " - " + info.artist;
    }

    // Update is called once per frame
    void Update()
    {
        
    }
}
