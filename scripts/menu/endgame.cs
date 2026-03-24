using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class endgame : MonoBehaviour
{
    [Header("Story UI")]
    [Tooltip("UI Text for the story header/title.")]
    [SerializeField] private Text headerText;

    [TextArea(1, 2)]
    [SerializeField] private string header =
        "SURVIVE THE NIGHTMARE OUTSIDE THE SCHOOL";

    [Tooltip("UI Text where the end story is typed out.")]
    [SerializeField] private Text storyText;
    [Tooltip("Back button GameObject to show after the story finishes.")]
    [SerializeField] private GameObject backButtonRoot;

    [TextArea(6, 12)]
    [SerializeField] private string story =
        "You run out of the school.\n" +
        "The fog is everywhere, but you see a small light ahead.\n\n" +
        "You walk toward the light and leave the dark school behind.\n\n" +
        "A cold whisper follows you in the wind:\n\n" +
        "\"We will see you again… when the lights go out.\"\n\n" +
        "[GAME OVER – YOU SURVIVED THE NIGHT]";

    [SerializeField, Range(0.01f, 0.2f)] private float typewriterInterval = 0.03f;

    private Coroutine _typewriterRoutine;

    [Header("Audio (optional)")]
    [Tooltip("AudioSource used to play button click SFX. If not assigned, will try GetComponent<AudioSource>() and then Camera.main.")]
    [SerializeField] private AudioSource audioSource;

    [Tooltip("Sound played when the Back button is clicked.")]
    [SerializeField] private AudioClip clickSfx;

    [SerializeField, Range(0f, 1f)] private float clickSfxVolume = 1f;

    [Tooltip("Delay scene loading slightly so the click SFX can be heard.")]
    [SerializeField] private bool delaySceneLoadForClick = true;

    [SerializeField, Range(0f, 0.5f)] private float clickDelaySeconds = 0.15f;

    private Coroutine _pendingLoad;
    private Coroutine _pendingStartMenuLoad;
    private bool _clickConsumed;
    private static bool s_cleanupPersistentObjectsAfterMenuLoad;
    private static bool s_sceneLoadedHookRegistered;

    private const int StartMenuBuildIndex = 0;

    [Header("Background Audio (optional)")]
    [Tooltip("AudioSource used to play endgame background audio. If not assigned, will try GetComponent<AudioSource>() and then the click SFX AudioSource.")]
    [SerializeField] private AudioSource bgAudioSource;

    [Tooltip("Background audio clip for the endgame screen.")]
    [SerializeField] private AudioClip bgClip;

    [SerializeField, Range(0f, 1f)] private float bgVolume = 0.6f;
    [SerializeField] private bool bgLoop = true;
    [SerializeField] private bool bgPlayOnStart = true;

    [Header("Scenes")]
    [Tooltip("Start menu scene to load when the Back button is clicked.")]
    [SerializeField] private string startMenuSceneName = "StartScene";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState()
    {
        s_cleanupPersistentObjectsAfterMenuLoad = false;
        s_sceneLoadedHookRegistered = false;
    }

    private void Awake()
    {
        EnsureSceneLoadedHook();

        if (audioSource == null)
        {
            audioSource = GetComponent<AudioSource>();
            if (audioSource == null && Camera.main != null)
                audioSource = Camera.main.GetComponent<AudioSource>();
        }

        if (bgAudioSource == null)
        {
            bgAudioSource = GetComponent<AudioSource>();
            if (bgAudioSource == null)
                bgAudioSource = audioSource;
        }
    }

    private void Start()
    {
        StartStoryTypewriter();
        PlayBackgroundAudio();
    }

    public void StartStoryTypewriter()
    {
        SetupHeader();

        if (storyText == null)
        {
            ShowBackButton();
            return;
        }

        if (_typewriterRoutine != null)
            StopCoroutine(_typewriterRoutine);

        HideBackButton();
        storyText.color = Color.red;
        _typewriterRoutine = StartCoroutine(CoTypeStory());
    }

    // Call this from the Back button
    public void BackButton()
    {
        if (!ConsumeClickOnce())
            return;

        SetBackButtonInteractable(false);

        if (delaySceneLoadForClick && clickDelaySeconds > 0f && isActiveAndEnabled)
        {
            QueueLoadAfterClick();
            return;
        }

        PlayClickSfx();
        LoadStartMenu();
    }

    private void LoadStartMenu()
    {
        if (_pendingStartMenuLoad != null)
            return;

        if (SafeSceneLoader.IsLoading)
        {
            _pendingStartMenuLoad = StartCoroutine(CoLoadStartMenuWhenReady());
            return;
        }

        BeginLoadStartMenu();
    }

    private void BeginLoadStartMenu()
    {
        try { Time.timeScale = 1f; } catch {}
        try { SceneController.SetLastExitDoorId(""); } catch {}
        try { LightResetEnforcer.ArmForNextLoad(); } catch {}
        CleanupBlackoutAndOverlays();

        s_cleanupPersistentObjectsAfterMenuLoad = true;

        if (SafeSceneLoader.LoadScene(StartMenuBuildIndex))
            return;

        string targetSceneName = ResolveStartMenuSceneName();
        if (!SafeSceneLoader.LoadScene(targetSceneName))
            Debug.LogError("[endgame] Failed to load StartScene from BackButton.", this);
    }

    private void PlayClickSfx()
    {
        if (audioSource == null || clickSfx == null)
            return;

        audioSource.PlayOneShot(clickSfx, clickSfxVolume);
    }

    private void PlayBackgroundAudio()
    {
        if (!bgPlayOnStart || bgAudioSource == null || bgClip == null)
            return;

        bgAudioSource.clip = bgClip;
        bgAudioSource.loop = bgLoop;
        bgAudioSource.volume = bgVolume;

        if (!bgAudioSource.isPlaying)
            bgAudioSource.Play();
    }

    private void QueueLoadAfterClick()
    {
        if (_pendingLoad != null)
            return;

        _pendingLoad = StartCoroutine(CoClickThenLoad());
    }

    private bool ConsumeClickOnce()
    {
        if (_clickConsumed)
            return false;

        _clickConsumed = true;
        return true;
    }

    private System.Collections.IEnumerator CoClickThenLoad()
    {
        PlayClickSfx();
        yield return new WaitForSecondsRealtime(clickDelaySeconds);
        _pendingLoad = null;
        LoadStartMenu();
    }

    private System.Collections.IEnumerator CoLoadStartMenuWhenReady()
    {
        while (SafeSceneLoader.IsLoading)
            yield return null;

        _pendingStartMenuLoad = null;
        BeginLoadStartMenu();
    }

    private static void EnsureSceneLoadedHook()
    {
        if (s_sceneLoadedHookRegistered)
            return;

        SceneManager.sceneLoaded += HandleSceneLoaded;
        s_sceneLoadedHookRegistered = true;
    }

    private static void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (!s_cleanupPersistentObjectsAfterMenuLoad)
            return;

        if (scene.buildIndex != StartMenuBuildIndex &&
            !string.Equals(scene.name, "StartScene", System.StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        s_cleanupPersistentObjectsAfterMenuLoad = false;
        CleanupPersistentObjectsAfterMenuLoad();
    }

    private System.Collections.IEnumerator CoTypeStory()
    {
        storyText.text = string.Empty;

        if (string.IsNullOrEmpty(story))
        {
            ShowBackButton();
            _typewriterRoutine = null;
            yield break;
        }

        for (int i = 0; i < story.Length; i++)
        {
            storyText.text += story[i];
            yield return new WaitForSecondsRealtime(typewriterInterval);
        }

        _typewriterRoutine = null;
        ShowBackButton();
    }

    private void SetupHeader()
    {
        if (headerText == null)
            return;

        headerText.color = Color.red;
        headerText.text = header;
    }

    private void HideBackButton()
    {
        if (backButtonRoot != null)
            backButtonRoot.SetActive(false);
    }

    private void ShowBackButton()
    {
        if (backButtonRoot != null)
            backButtonRoot.SetActive(true);

        SetBackButtonInteractable(true);
    }

    // Cleanup any persistent blackout/overlays from jumpscare before reloading scenes
    void CleanupBlackoutAndOverlays()
    {
        try
        {
            // Destroy jumpscare overlay if present
            if (JumpscarePeta.Instance != null)
            {
                Destroy(JumpscarePeta.Instance.gameObject);
            }
        }
        catch {}

        try
        {
            // Restore darkness/flashlight systems
            var dv = FindObjectOfType<DarkVision>();
            if (dv != null)
            {
                dv.enabled = true;
            }
            var overlay = GameObject.Find("DarknessOverlayCanvas");
            if (overlay != null) overlay.SetActive(true);
        }
        catch {}

        // Intentionally do not force-enable scene or player lights here.
        // We want the player to re-activate their own flashlight after restart.

        try
        {
            // Unmute audio sources globally and re-enable typical movement scripts
            var allSources = FindObjectsOfType<AudioSource>();
            foreach (var src in allSources)
            {
                if (src == null) continue;
                src.mute = false;
                if (!src.enabled) src.enabled = true;
            }

            // Re-enable common gameplay scripts that might have been disabled by jumpscare
            var player = GameObject.FindGameObjectWithTag("Player");
            if (player == null) player = GameObject.Find("Player");
            if (player != null)
            {
                var pm = player.GetComponent<PlayerMovement>();
                if (pm != null) pm.enabled = true;
                var anim = player.GetComponent<Animator>();
                if (anim != null) anim.enabled = true;
                var rb = player.GetComponent<Rigidbody2D>();
                if (rb != null)
                {
                    rb.simulated = true;
                    if (rb.constraints != RigidbodyConstraints2D.None)
                    {
                        // ensure not frozen vertically or completely
                        rb.constraints = RigidbodyConstraints2D.FreezeRotation;
                    }
                }
            }
        }
        catch {}
    }

    private void SetBackButtonInteractable(bool interactable)
    {
        if (backButtonRoot == null)
            return;

        Button button = backButtonRoot.GetComponent<Button>();
        if (button == null)
            button = backButtonRoot.GetComponentInChildren<Button>(true);

        if (button != null)
            button.interactable = interactable;
    }

    private static void CleanupPersistentObjectsAfterMenuLoad()
    {
        try
        {
            Time.timeScale = 1f;
        }
        catch {}

        try
        {
            PlayerPrefs.DeleteAll();
            PlayerPrefs.Save();
        }
        catch {}

        try
        {
            SceneController.SetLastExitDoorId("");
        }
        catch {}

        try
        {
            var overlay = GameObject.Find("DarknessOverlayCanvas");
            if (overlay != null)
                Object.Destroy(overlay);
        }
        catch {}

        try
        {
            var all = Resources.FindObjectsOfTypeAll<GameObject>();
            foreach (var go in all)
            {
                if (go == null) continue;
                var sc = go.scene;
                if (!sc.IsValid() || sc.name != "DontDestroyOnLoad") continue;
                if (ShouldPreservePersistentObject(go)) continue;
                Object.Destroy(go);
            }
        }
        catch {}
    }

    private static bool ShouldPreservePersistentObject(GameObject go)
    {
        if (go == null)
            return false;

        return go.GetComponent<LightResetEnforcer>() != null ||
               go.GetComponent<SafeSceneLoader>() != null;
    }

    private string ResolveStartMenuSceneName()
    {
        if (string.IsNullOrWhiteSpace(startMenuSceneName) ||
            string.Equals(startMenuSceneName, "startscene", System.StringComparison.OrdinalIgnoreCase))
        {
            return "StartScene";
        }

        return startMenuSceneName;
    }
}
