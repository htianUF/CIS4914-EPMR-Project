using TMPro;
using UnityEngine.UI;
using UnityEngine;
using UnityEngine.SceneManagement;

public class MainMenu : MonoBehaviour
{
    [SerializeField] private Button signInButton;
    [SerializeField] private Button startButton;
    [SerializeField] private Transform signInForm;
    [SerializeField] private TMP_InputField usernameInput;
    [SerializeField] private TMP_InputField passwordInput;

    void Awake()
    {
        startButton.gameObject.SetActive(false);
        signInForm.gameObject.SetActive(false);
    }

    public void OpenSignInForm()
    {
        signInForm.gameObject.SetActive(true);
        signInButton.gameObject.SetActive(false);
    }

    public void CloseSignInForm()
    {
        signInForm.gameObject.SetActive(false);
        usernameInput.text = string.Empty;
        passwordInput.text = string.Empty;
        signInButton.gameObject.SetActive(true);
    }

    public void SubmitSignIn()
    {
        Debug.Log($"Username: {usernameInput.text}, Password: {passwordInput.text}");
        CloseSignInForm();
        startButton.gameObject.SetActive(true);
        signInButton.gameObject.SetActive(false);
    }

    public void StartSession()
    {
        // TODO: validate user is signed in (comes after implementing supabase client auth)
        DataManager.Sessions.Clear();
        SceneManager.LoadScene("SongFetcher");
    }
}
