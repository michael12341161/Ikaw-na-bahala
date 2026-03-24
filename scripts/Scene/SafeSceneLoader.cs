using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

[DisallowMultipleComponent]
public sealed class SafeSceneLoader : MonoBehaviour
{
    public static SafeSceneLoader Instance { get; private set; }

    [Header("Memory Cleanup")]
    [SerializeField] private bool unloadUnusedAssetsBeforeLoad = true;
    [SerializeField] private bool unloadUnusedAssetsAfterLoad = true;
    [SerializeField] private bool collectGarbageBeforeLoad = true;
    [SerializeField] private bool collectGarbageAfterLoad = true;

    [Header("Behaviour")]
    [SerializeField] private bool persistAcrossScenes = true;
    [SerializeField, Min(0f)] private float settleDelaySeconds = 0.05f;

    private bool _isLoading;
    private string _lastError = string.Empty;
    private Coroutine _loadRoutine;

    public static bool IsLoading
    {
        get { return Instance != null && Instance._isLoading; }
    }

    public static string LastError
    {
        get { return Instance != null ? Instance._lastError : string.Empty; }
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;

        if (!persistAcrossScenes)
            return;

        if (transform.parent != null)
            transform.SetParent(null);

        DontDestroyOnLoad(gameObject);
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    public void LoadSceneByName(string sceneName)
    {
        LoadScene(sceneName);
    }

    public void LoadSceneByBuildIndex(int buildIndex)
    {
        LoadScene(buildIndex);
    }

    public static bool LoadScene(string sceneName)
    {
        return EnsureInstance().TryBeginSceneLoad(sceneName, -1);
    }

    public static bool LoadScene(int buildIndex)
    {
        return EnsureInstance().TryBeginSceneLoad(null, buildIndex);
    }

    private static SafeSceneLoader EnsureInstance()
    {
        if (Instance != null)
            return Instance;

        SafeSceneLoader existing = FindObjectOfType<SafeSceneLoader>();
        if (existing != null)
        {
            Instance = existing;
            return existing;
        }

        GameObject loaderObject = new GameObject("SafeSceneLoader");
        return loaderObject.AddComponent<SafeSceneLoader>();
    }

    private bool TryBeginSceneLoad(string sceneName, int buildIndex)
    {
        if (_isLoading)
        {
            Debug.LogWarning("[SafeSceneLoader] Scene load ignored because another load is already in progress.", this);
            return false;
        }

        string validationError;
        if (!ValidateTarget(sceneName, buildIndex, out validationError))
        {
            FailSceneLoad(validationError);
            return false;
        }

        if (_loadRoutine != null)
            StopCoroutine(_loadRoutine);

        _loadRoutine = StartCoroutine(LoadSceneRoutine(sceneName, buildIndex));
        return true;
    }

    private static bool ValidateTarget(string sceneName, int buildIndex, out string error)
    {
        if (buildIndex >= 0)
        {
            if (buildIndex >= SceneManager.sceneCountInBuildSettings)
            {
                error = "[SafeSceneLoader] Build index " + buildIndex + " is outside Build Settings.";
                return false;
            }

            string scenePath = SceneUtility.GetScenePathByBuildIndex(buildIndex);
            if (string.IsNullOrEmpty(scenePath))
            {
                error = "[SafeSceneLoader] Build index " + buildIndex + " has no valid scene path.";
                return false;
            }

            error = null;
            return true;
        }

        if (string.IsNullOrWhiteSpace(sceneName))
        {
            error = "[SafeSceneLoader] Scene name is empty.";
            return false;
        }

        if (!Application.CanStreamedLevelBeLoaded(sceneName))
        {
            error = "[SafeSceneLoader] Scene '" + sceneName + "' is not loadable. Add it to Build Settings or fix the name.";
            return false;
        }

        error = null;
        return true;
    }

    private IEnumerator LoadSceneRoutine(string sceneName, int buildIndex)
    {
        _isLoading = true;
        _lastError = string.Empty;

        string targetLabel = buildIndex >= 0 ? "build index " + buildIndex : "scene '" + sceneName + "'";

        yield return null;

        if (unloadUnusedAssetsBeforeLoad)
            yield return UnloadUnusedAssetsStep("before loading " + targetLabel);

        if (collectGarbageBeforeLoad)
            RunGarbageCollection();

        if (settleDelaySeconds > 0f)
            yield return new WaitForSecondsRealtime(settleDelaySeconds);

        AsyncOperation loadOperation = null;

        try
        {
            loadOperation = buildIndex >= 0
                ? SceneManager.LoadSceneAsync(buildIndex, LoadSceneMode.Single)
                : SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Single);
        }
        catch (System.Exception ex)
        {
            FailSceneLoad("[SafeSceneLoader] Exception while starting async load for " + targetLabel + ": " + ex.Message);
            yield break;
        }

        if (loadOperation == null)
        {
            FailSceneLoad("[SafeSceneLoader] Unity returned a null AsyncOperation for " + targetLabel + ".");
            yield break;
        }

        loadOperation.allowSceneActivation = true;

        while (!loadOperation.isDone)
            yield return null;

        yield return null;

        if (unloadUnusedAssetsAfterLoad)
            yield return UnloadUnusedAssetsStep("after loading " + targetLabel);

        if (collectGarbageAfterLoad)
            RunGarbageCollection();

        _isLoading = false;
        _loadRoutine = null;
    }

    private IEnumerator UnloadUnusedAssetsStep(string context)
    {
        AsyncOperation unloadOperation = null;

        try
        {
            unloadOperation = Resources.UnloadUnusedAssets();
        }
        catch (System.Exception ex)
        {
            Debug.LogWarning("[SafeSceneLoader] UnloadUnusedAssets failed " + context + ": " + ex.Message, this);
        }

        while (unloadOperation != null && !unloadOperation.isDone)
            yield return null;
    }

    private static void RunGarbageCollection()
    {
        try
        {
            System.GC.Collect();
            System.GC.WaitForPendingFinalizers();
            System.GC.Collect();
        }
        catch (System.Exception ex)
        {
            Debug.LogWarning("[SafeSceneLoader] GC.Collect failed: " + ex.Message);
        }
    }

    private void FailSceneLoad(string error)
    {
        _lastError = error;
        _isLoading = false;
        _loadRoutine = null;
        Debug.LogError(error, this);
    }
}
