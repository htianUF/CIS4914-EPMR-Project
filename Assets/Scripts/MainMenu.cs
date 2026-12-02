using TMPro;
using UnityEngine.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using System.IO;

public class MainMenu : MonoBehaviour
{
    [SerializeField] private Button quitButton;
    [SerializeField] private Button signInButton;
    [SerializeField] private Button startButton;
    [SerializeField] private Transform signInForm;
    [SerializeField] private Button submitFormButton;
    [SerializeField] private Button cancelFormButton;
    [SerializeField] private TMP_InputField usernameInput;
    [SerializeField] private TMP_InputField passwordInput;
    [SerializeField] private TMP_Text errText;
    [SerializeField] private TMP_Text loadingText;
    private bool isSigningIn;
    private bool isSignInFormOpen;
    private bool wasSignedIn;

    void Awake()
    {
        signInButton.onClick.AddListener(OpenSignInForm);
        startButton.onClick.AddListener(StartSession);
        submitFormButton.onClick.AddListener(SubmitSignIn);
        cancelFormButton.onClick.AddListener(CloseSignInForm);
        quitButton.onClick.AddListener(QuitGame);

        errText.gameObject.SetActive(false);
        RefreshMenu();
    }

    void Update()
    {
        if (DataManager.IsSignedIn != wasSignedIn) RefreshMenu();
    }

    private void RefreshMenu()
    {
        bool signedIn = DataManager.IsSignedIn;
        wasSignedIn = signedIn;
        if (signedIn) isSignInFormOpen = false;

        startButton.gameObject.SetActive(signedIn);
        startButton.interactable = !isSigningIn;
        signInButton.gameObject.SetActive(!signedIn && !isSignInFormOpen);
        signInForm.gameObject.SetActive(isSignInFormOpen);
        submitFormButton.gameObject.SetActive(isSignInFormOpen && !isSigningIn);
        cancelFormButton.gameObject.SetActive(isSignInFormOpen && !isSigningIn);
        loadingText.gameObject.SetActive(isSignInFormOpen && isSigningIn);
        usernameInput.interactable = !isSigningIn;
        passwordInput.interactable = !isSigningIn;
        if (!isSignInFormOpen) errText.gameObject.SetActive(false);
        quitButton.gameObject.SetActive(!isSignInFormOpen);
    }

    public void OpenSignInForm()
    {
        errText.gameObject.SetActive(false);
        isSignInFormOpen = true;
        RefreshMenu();
    }

    public void CloseSignInForm()
    {
        if (isSigningIn) return;

        errText.gameObject.SetActive(false);
        isSignInFormOpen = false;
        usernameInput.text = string.Empty;
        passwordInput.text = string.Empty;
        RefreshMenu();
    }

    public async void SubmitSignIn()
    {
        if (isSigningIn) return;

        SetSigningIn(true);
        errText.gameObject.SetActive(false);
        DataManager.SignInResult result;
        try
        {
            result = await DataManager.handleSignIn(usernameInput.text, passwordInput.text);
        }
        finally
        {
            if (this != null) SetSigningIn(false);
        }

        if (this == null) return;

        if (result == DataManager.SignInResult.Success)
        {
            CloseSignInForm();
        }
        else
        {
            errText.text = result == DataManager.SignInResult.InvalidCredentials
                ? "Invalid username or password"
                : "Server error, please try again in a moment";
            errText.gameObject.SetActive(true);
        }
    }

    private void SetSigningIn(bool signingIn)
    {
        isSigningIn = signingIn;
        RefreshMenu();
    }

    public void StartSession()
    {
        if (!DataManager.IsSignedIn)
        {
            OpenSignInForm();
            return;
        }
        DataManager.Sessions.Clear();
        DataManager.playlistSessionId = System.Guid.NewGuid().ToString();
        DataManager.playlistSessionStartedAt = System.DateTime.UtcNow.ToString("O");
        SceneManager.LoadScene("SongFetcher");
    }

    public void QuitGame()
    {
        try
        {
            if (DataManager.tmpDownloadDir != null)
            {
                Directory.Delete(DataManager.tmpDownloadDir, true);
            }
        }
        catch (DirectoryNotFoundException)
        {
            // The temporary directory has already been removed.
        }
        catch (IOException exception)
        {
            Debug.LogWarning($"Could not delete temporary downloads: {exception.Message}", this);
        }
        catch (System.UnauthorizedAccessException exception)
        {
            Debug.LogWarning($"Could not delete temporary downloads: {exception.Message}", this);
        }
        finally
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
