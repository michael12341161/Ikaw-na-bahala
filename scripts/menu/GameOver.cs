using UnityEngine;
using UnityEngine.SceneManagement;

public class GameOver : MonoBehaviour
{
    [Header("Audio (optional)")]
    [Tooltip("AudioSource used to play button click SFX. If not assigned, will try GetComponent<AudioSource>() and then Camera.main.")]
    [SerializeField] private AudioSource audioSource;

    [Tooltip("Sound played when the Play button is clicked.")]
    [SerializeField] private AudioClip playClickSfx;

    [Tooltip("Sound played when the Exit button is clicked. If not set, Play click SFX will be used.")]
    [SerializeField] private AudioClip exitClickSfx;

    [SerializeField, Range(0f, 1f)] private float clickSfxVolume = 1f;

    [Tooltip("Delay scene loading slightly so the click SFX can be heard.")]
    [SerializeField] private bool delaySceneLoadForClick = true;

    [SerializeField, Range(0f, 0.5f)] private float clickDelaySeconds = 0.15f;

    private Coroutine _pendingLoad;
    private bool _clickConsumed;
    private static bool s_cleanupPersistentObjectsOnNextLoad;
    private static bool s_sceneLoadedHookRegistered;

    private const int StartSceneBuildIndex = 0;

    [Header("Background Audio (optional)")]
    [Tooltip("AudioSource used to play game over background audio. If not assigned, will try GetComponent<AudioSource>() and then the click SFX AudioSource.")]
    [SerializeField] private AudioSource bgAudioSource;

    [Tooltip("Background audio clip for the game over screen.")]
    [SerializeField] private AudioClip bgClip;

    [SerializeField, Range(0f, 1f)] private float bgVolume = 0.6f;
    [SerializeField] private bool bgLoop = true;
    [SerializeField] private bool bgPlayOnStart = true;

    [Header("Scenes")]
    [Tooltip("Main gameplay scene to load when the Play button is clicked.")]
    [SerializeField] private string mainSceneName = "5th";

    [Tooltip("Start menu scene to load when the Exit button is clicked.")]
    [SerializeField] private string startMenuSceneName = "StartScene";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState()
    {
        s_cleanupPersistentObjectsOnNextLoad = false;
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
        PlayBackgroundAudio();
    }

    // New method for UI: call this from the Play button
    public void Play()
    {
        if (!ConsumeClickOnce())
            return;

        if (delaySceneLoadForClick && clickDelaySeconds > 0f && isActiveAndEnabled)
        {
            QueueLoadAfterClick(playClickSfx, LoadMainScene);
            return;
        }

        PlayClickSfx(playClickSfx);
        if (string.IsNullOrEmpty(mainSceneName))
            mainSceneName = "5th";

        try { SceneController.SetLastExitDoorId(""); } catch {}
        try { LightResetEnforcer.Disarm(); } catch {}
        CleanupBlackoutAndOverlays();
        ForcePlayerFlashlightOff();
        PlayAgainspawn.RequestPlayAgainSpawn(false);
        s_cleanupPersistentObjectsOnNextLoad = false;

        if (!SafeSceneLoader.LoadScene(mainSceneName))
            Debug.LogError("[GameOver] Failed to load gameplay scene from Play button.", this);
    }

    // Backward compatibility with existing UI bindings
    public void PlayAgainButton()
    {
        Play();
    }

    // Cleanup any persistent blackout/overlays from jumpscare before reloading scenes
    void CleanupBlackoutAndOverlays()
    {
        try { InputLock.Unlock(); } catch {}
        try { Time.timeScale = 1f; } catch {}
        try { AudioListener.pause = false; } catch {}

        try
        {
            // Destroy persistent jumpscare controllers before reloading gameplay,
            // so the fresh scene instances can initialize normally.
            if (JumpscarePeta.Instance != null)
                Destroy(JumpscarePeta.Instance.gameObject);
        }
        catch {}

        try
        {
            if (jumpscarewhitegirl.Instance != null)
                Destroy(jumpscarewhitegirl.Instance.gameObject);
        }
        catch {}

        try
        {
            if (jumpscarewhitelady.Instance != null)
                Destroy(jumpscarewhitelady.Instance.gameObject);
        }
        catch {}

        try
        {
            if (jumpscarecrazydog.Instance != null)
                Destroy(jumpscarecrazydog.Instance.gameObject);
        }
        catch {}

        try
        {
            if (jumpscareshortman.Instance != null)
                Destroy(jumpscareshortman.Instance.gameObject);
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

        // Intentionally do not force a flashlight state here.
        // Replay restore and normal scene setup decide the correct result.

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
                var mobile = player.GetComponent<MobilePlayerController>();
                var pm = player.GetComponent<PlayerMovement>();
                if (mobile != null)
                {
                    mobile.enabled = true;
                    if (pm != null) pm.enabled = false;
                }
                else if (pm != null)
                {
                    pm.enabled = true;
                }

                var anim = player.GetComponent<Animator>();
                if (anim != null)
                {
                    anim.enabled = true;
                    anim.Rebind();
                    anim.Update(0f);
                }

                var groundDetector = player.GetComponent<GroundDetector2D>();
                if (groundDetector != null)
                {
                    groundDetector.enabled = true;
                    groundDetector.RefreshGroundedState();
                }

                var rb = player.GetComponent<Rigidbody2D>();
                if (rb != null)
                {
                    rb.simulated = true;
                    rb.velocity = Vector2.zero;
                    rb.angularVelocity = 0f;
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

    public void ExitButton()
    {
        if (!ConsumeClickOnce())
            return;

        if (delaySceneLoadForClick && clickDelaySeconds > 0f && isActiveAndEnabled)
        {
            QueueLoadAfterClick(exitClickSfx, LoadStartMenuScene);
            return;
        }

        PlayClickSfx(exitClickSfx);

        try { SceneController.SetLastExitDoorId(""); } catch {}
        try { LightResetEnforcer.ArmForNextLoad(); } catch {}
        CleanupBlackoutAndOverlays();
        s_cleanupPersistentObjectsOnNextLoad = true;

        LoadStartMenuScene();
    }

    private void PlayClickSfx(AudioClip clip)
    {
        if (audioSource == null)
            return;

        if (clip == null)
            clip = playClickSfx;

        if (clip != null)
            audioSource.PlayOneShot(clip, clickSfxVolume);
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

    private bool ConsumeClickOnce()
    {
        if (_clickConsumed)
            return false;

        _clickConsumed = true;
        return true;
    }

    private void QueueLoadAfterClick(AudioClip clip, System.Action loadAction)
    {
        if (_pendingLoad != null)
            return;

        _pendingLoad = StartCoroutine(CoClickThenLoad(clip, loadAction));
    }

    private System.Collections.IEnumerator CoClickThenLoad(AudioClip clip, System.Action loadAction)
    {
        PlayClickSfx(clip);
        yield return new WaitForSeconds(clickDelaySeconds);
        _pendingLoad = null;
        loadAction?.Invoke();
    }

    private void LoadMainScene()
    {
        if (string.IsNullOrEmpty(mainSceneName))
            mainSceneName = "5th";

        try { SceneController.SetLastExitDoorId(""); } catch {}
        try { LightResetEnforcer.Disarm(); } catch {}
        CleanupBlackoutAndOverlays();
        ForcePlayerFlashlightOff();
        PlayAgainspawn.RequestPlayAgainSpawn(false);
        s_cleanupPersistentObjectsOnNextLoad = false;

        if (!SafeSceneLoader.LoadScene(mainSceneName))
            Debug.LogError("[GameOver] Failed to load gameplay scene from PlayAgain.", this);
    }

    private void LoadStartMenuScene()
    {
        try { SceneController.SetLastExitDoorId(""); } catch {}
        try { LightResetEnforcer.ArmForNextLoad(); } catch {}
        CleanupBlackoutAndOverlays();
        s_cleanupPersistentObjectsOnNextLoad = true;

        if (!SafeSceneLoader.LoadScene(StartSceneBuildIndex) &&
            !SafeSceneLoader.LoadScene(ResolveStartMenuSceneName()))
        {
            Debug.LogError("[GameOver] Failed to load StartScene from Exit button.", this);
        }
    }

    private void ForcePlayerFlashlightOff()
    {
        try
        {
            var player = GameObject.FindGameObjectWithTag("Player");
            if (player == null)
                player = GameObject.Find("Player");

            if (player == null)
                return;

            var mobile = player.GetComponent<MobilePlayerController>();
            if (mobile != null)
                mobile.SetFlashlightState(false);

            var pm = player.GetComponent<PlayerMovement>();
            if (pm != null)
                pm.SetFlashlightState(false);

            var anim = player.GetComponent<Animator>();
            if (anim != null)
            {
                anim.SetBool("walkf", false);
                anim.SetBool("runf", false);
                anim.SetBool("idlef", false);
            }
        }
        catch {}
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
        if (!s_cleanupPersistentObjectsOnNextLoad)
            return;

        s_cleanupPersistentObjectsOnNextLoad = false;
        CleanupPersistentObjectsAfterLoad();
    }

    private static void CleanupPersistentObjectsAfterLoad()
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
