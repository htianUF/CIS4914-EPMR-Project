using UnityEngine;
using UnityEngine.SceneManagement;

public class MainMenu : MonoBehaviour
{
    public void StartSession()
    {
        DataManager.Sessions.Clear();
        SceneManager.LoadScene("SongFetcher");
    }
}
