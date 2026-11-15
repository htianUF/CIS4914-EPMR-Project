using TMPro;
using UnityEngine.UI;
using UnityEngine;
using UnityEngine.SceneManagement;

public class MainMenu : MonoBehaviour
{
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

    void Awake()
    {
        startButton.gameObject.SetActive(false);
        signInForm.gameObject.SetActive(false);
        errText.gameObject.SetActive(false);
        SetSigningIn(false);
        
        signInButton.onClick.AddListener(OpenSignInForm);
        startButton.onClick.AddListener(StartSession);
        submitFormButton.onClick.AddListener(SubmitSignIn);
        cancelFormButton.onClick.AddListener(CloseSignInForm);
    }

    public void OpenSignInForm()
    {
        errText.gameObject.SetActive(false);
        signInForm.gameObject.SetActive(true);
        signInButton.gameObject.SetActive(false);
    }

    public void CloseSignInForm()
    {
        if (isSigningIn) return;

        errText.gameObject.SetActive(false);
        signInForm.gameObject.SetActive(false);
        usernameInput.text = string.Empty;
        passwordInput.text = string.Empty;
        signInButton.gameObject.SetActive(true);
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
            startButton.gameObject.SetActive(true);
            signInButton.gameObject.SetActive(false);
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
        submitFormButton.gameObject.SetActive(!signingIn);
        cancelFormButton.gameObject.SetActive(!signingIn);
        loadingText.gameObject.SetActive(signingIn);
    }

    public void StartSession()
    {
        // TODO: validate user is signed in (comes after implementing supabase client auth)
        DataManager.Sessions.Clear();
        SceneManager.LoadScene("SongFetcher");
    }
}
