using System;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

[DisallowMultipleComponent]
[RequireComponent(typeof(Canvas))]
public class MobileSceneBootstrap : MonoBehaviour
{
    [Header("Gameplay Scenes")]
    [Tooltip("The mobile controller stays visible only in these gameplay scenes.")]
    [SerializeField] private string[] enabledSceneNames = { "5th", "4th", "3rd", "2nd", "1st" };

    [Header("Canvas")]
    [Tooltip("Canvas used by the existing mobile controls. If empty, this GameObject's Canvas is used.")]
    [SerializeField] private Canvas targetCanvas;

    [Tooltip("GraphicRaycaster used for the mobile buttons. If empty, this GameObject's GraphicRaycaster is used.")]
    [SerializeField] private GraphicRaycaster targetRaycaster;

    [Tooltip("CanvasScaler used by the mobile buttons. If empty, this GameObject's CanvasScaler is used.")]
    [SerializeField] private CanvasScaler targetScaler;

    [Tooltip("Keeps the mobile controls above the darkness overlay and pause UI.")]
    [SerializeField] private bool forceSortingOrder = true;

    [SerializeField] private int sortingOrder = 6000;

    [Header("Responsive UI")]
    [Tooltip("Forces the mobile canvas to use Scale With Screen Size.")]
    [SerializeField] private bool configureCanvasScaler = true;

    [Tooltip("Reference resolution used by the mobile canvas scaler.")]
    [SerializeField] private Vector2 referenceResolution = new Vector2(1080f, 1920f);

    [Tooltip("Canvas Scaler Match Width Or Height value.")]
    [Range(0f, 1f)]
    [SerializeField] private float matchWidthOrHeight = 0.5f;

    [Tooltip("Automatically adds responsive sizing to Button components under the mobile canvas.")]
    [SerializeField] private bool autoConfigureResponsiveButtons = true;

    [Tooltip("Default responsive scale mode used when a button does not already have a ResponsiveMobileButton.")]
    [SerializeField] private ResponsiveMobileButton.SizeScaleMode defaultButtonScaleMode = ResponsiveMobileButton.SizeScaleMode.Width;

    private static MobileSceneBootstrap instance;

    private void Reset()
    {
        CacheReferences();
    }

    private void Awake()
    {
        CacheReferences();
        ConfigureCanvasScaler();

        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
        DontDestroyOnLoad(gameObject);
        SceneManager.sceneLoaded += HandleSceneLoaded;

        DestroyDuplicateMobileCanvases();
        ConfigureResponsiveButtons();
        ApplySceneState(SceneManager.GetActiveScene().name);
    }

    private void OnDestroy()
    {
        if (instance != this)
            return;

        SceneManager.sceneLoaded -= HandleSceneLoaded;
        instance = null;
    }

    private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        CacheReferences();
        ConfigureCanvasScaler();
        DestroyDuplicateMobileCanvases();
        ConfigureResponsiveButtons();
        ApplySceneState(scene.name);
    }

    private void CacheReferences()
    {
        if (targetCanvas == null)
            targetCanvas = GetComponent<Canvas>();

        if (targetRaycaster == null)
            targetRaycaster = GetComponent<GraphicRaycaster>();

        if (targetScaler == null)
            targetScaler = GetComponent<CanvasScaler>();
    }

    private void ApplySceneState(string sceneName)
    {
        bool shouldShow = IsEnabledScene(sceneName);

        ConfigureCanvasScaler();

        if (targetCanvas != null)
        {
            targetCanvas.enabled = shouldShow;

            if (forceSortingOrder)
            {
                targetCanvas.overrideSorting = true;
                targetCanvas.sortingOrder = Mathf.Max(targetCanvas.sortingOrder, sortingOrder);
            }
        }

        if (targetRaycaster != null)
            targetRaycaster.enabled = shouldShow;

        if (shouldShow)
            ConfigureResponsiveButtons();
    }

    private void ConfigureCanvasScaler()
    {
        if (!configureCanvasScaler || targetScaler == null)
            return;

        targetScaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        targetScaler.referenceResolution = referenceResolution;
        targetScaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        targetScaler.matchWidthOrHeight = Mathf.Clamp01(matchWidthOrHeight);
    }

    private void ConfigureResponsiveButtons()
    {
        if (!autoConfigureResponsiveButtons || targetCanvas == null)
            return;

        Button[] buttons = targetCanvas.GetComponentsInChildren<Button>(true);

        for (int i = 0; i < buttons.Length; i++)
        {
            Button button = buttons[i];
            if (button == null)
                continue;

            ResponsiveMobileButton responsiveButton = button.GetComponent<ResponsiveMobileButton>();
            if (responsiveButton == null)
            {
                responsiveButton = button.gameObject.AddComponent<ResponsiveMobileButton>();
                responsiveButton.Configure(referenceResolution, defaultButtonScaleMode, ResponsiveMobileButton.AnchorPreset.KeepCurrent, true);
            }
            else
            {
                responsiveButton.RefreshLayout();
            }
        }
    }

    private bool IsEnabledScene(string sceneName)
    {
        if (string.IsNullOrWhiteSpace(sceneName))
            return false;

        if (enabledSceneNames == null || enabledSceneNames.Length == 0)
            return true;

        for (int i = 0; i < enabledSceneNames.Length; i++)
        {
            if (string.Equals(enabledSceneNames[i], sceneName, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    private void DestroyDuplicateMobileCanvases()
    {
        Canvas[] canvases = Resources.FindObjectsOfTypeAll<Canvas>();

        for (int i = 0; i < canvases.Length; i++)
        {
            Canvas candidate = canvases[i];
            if (candidate == null || candidate == targetCanvas)
                continue;

            GameObject candidateObject = candidate.gameObject;
            if (candidateObject == null || !candidateObject.scene.IsValid())
                continue;

            if (!candidateObject.scene.isLoaded && candidateObject.scene.name != "DontDestroyOnLoad")
                continue;

            if (!IsMobileCanvas(candidate))
                continue;

            Destroy(candidateObject);
        }
    }

    private bool IsMobileCanvas(Canvas candidate)
    {
        if (candidate == null)
            return false;

        if (string.Equals(candidate.name, "mobile", StringComparison.OrdinalIgnoreCase))
            return true;

        int matchedButtonCount = 0;

        if (FindNamedDescendant(candidate.transform, "JumpButton") != null)
            matchedButtonCount++;

        if (FindNamedDescendant(candidate.transform, "SprintButton") != null)
            matchedButtonCount++;

        if (FindNamedDescendant(candidate.transform, "FlashlightButton") != null)
            matchedButtonCount++;

        if (FindNamedDescendant(candidate.transform, "PickUpItem") != null)
            matchedButtonCount++;

        if (FindNamedDescendant(candidate.transform, "Door") != null)
            matchedButtonCount++;

        return matchedButtonCount >= 2;
    }

    private Transform FindNamedDescendant(Transform root, string targetName)
    {
        if (root == null || string.IsNullOrEmpty(targetName))
            return null;

        if (root.name == targetName)
            return root;

        for (int i = 0; i < root.childCount; i++)
        {
            Transform match = FindNamedDescendant(root.GetChild(i), targetName);
            if (match != null)
                return match;
        }

        return null;
    }
}
