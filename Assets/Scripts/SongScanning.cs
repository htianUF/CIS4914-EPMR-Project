// Attributions: https://github.com/bodhid/GuitarHeroUnity
// TODO: add unit tests for LoadSetlist and reading song data
using System.Collections.Generic;
using System.Collections;
using UnityEngine;
using System.IO;
using UnityEngine.SceneManagement;
using System.Threading;
using System.Text;
using System.Linq;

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
        public int songId;
        public FileInfo fileInfo;
        public FileInfo playbackFileInfo;
        public string artist, name, displayArtist, displayName;
    }

    void Start()
    {
        allSongs = null;
        Application.backgroundLoadingPriority = UnityEngine.ThreadPriority.Low;
        setlistPath = Path.Combine(Application.dataPath, "..", "Setlists", setlist);
        StartCoroutine(ScanAndContinue());
    }

    private IEnumerator ScanAndContinue()
    {
        AsyncOperation asyncLoad = SceneManager.LoadSceneAsync("SongSelector", LoadSceneMode.Single);
        asyncLoad.allowSceneActivation = false;
        while (songs == null)
        {
            // Use a unique tmp/ directory so retries never reuse incomplete downloads.
            string directory = Path.Combine(Path.GetTempPath(), "tmp", "epmr-songs", System.Guid.NewGuid().ToString("N"));
            var load = DataManager.LoadUserPlaylist(directory);
            while (!load.IsCompleted) yield return null;
            if (load.IsFaulted || load.IsCanceled)
            {
                var error = load.Exception?.GetBaseException();
                if (error is Supabase.Postgrest.Exceptions.PostgrestException databaseError)
                {
                    // Log database diagnostics only, never the request headers or session.
                    Debug.LogWarning($"Playlist query failed (HTTP {databaseError.StatusCode}): {databaseError.Content ?? databaseError.Message}");
                }
                else
                {
                    Debug.LogWarning($"Playlist loading failed: {error?.GetType().Name}: {error?.Message ?? "Operation canceled"}");
                }
                loadError = "Could not load your playlist. Check that you have set an active playlist in your dashboard.";
                try { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
                catch (IOException) { Debug.LogWarning("Could not remove incomplete song downloads."); }
                catch (System.UnauthorizedAccessException) { Debug.LogWarning("Permission denied removing incomplete song downloads."); }
                retryRequested = false;
                while (!retryRequested) yield return null;
                loadError = null;
            }
            else songs = load.Result;
        }
        allSongs = songs;
        if  (DataManager.playlistSongIds == null)
        {
            DataManager.playlistSongIds = allSongs.Select(song => song.songId).ToHashSet();
        }
        while (asyncLoad.progress < 0.9f)
        {
			UnityEngine.Debug.Log("Still loading scene: " + asyncLoad.progress);
			yield return null;
		}
        asyncLoad.allowSceneActivation = true;
        yield return asyncLoad;
    }

    private string loadError;
    private bool retryRequested;

    void OnGUI()
    {
        if (loadError == null) return;
        GUILayout.BeginArea(new Rect(30, 30, Screen.width - 60, 180), GUI.skin.box);
        GUILayout.Label(loadError);
        if (GUILayout.Button("Retry")) retryRequested = true;
        GUILayout.EndArea();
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
