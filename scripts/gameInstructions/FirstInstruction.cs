using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Shows an instruction image once on scene load, blocks player control while visible,
/// and waits for the player to close it via a Close button.
/// </summary>
public class FirstInstruction : MonoBehaviour
{
    public static bool IsInstructionOpen { get; private set; }

    [Header("UI")]
    [Tooltip("Instruction UI Image (assigned in Inspector).")]
    [SerializeField] private Image instructionImage;

    [Tooltip("Close button that hides the instructions (assigned in Inspector).")]
    [SerializeField] private Button closeButton;

    [Header("Reopen Icon (On-Screen)")]
    [Tooltip("Optional icon texture shown after the instruction panel is closed. If empty, a small 'I' button is shown instead.")]
    [SerializeField] private Texture2D reopenInstructionIcon;

    [Tooltip("Icon size in pixels.")]
    [SerializeField] private Vector2 reopenIconSize = new Vector2(34f, 34f);

    [Tooltip("Top-left screen offset in pixels.")]
    [SerializeField] private Vector2 reopenIconOffset = new Vector2(20f, 140f);

    [Tooltip("Hide the reopen icon while the full instruction panel is open.")]
    [SerializeField] private bool hideIconWhileInstructionOpen = true;

    [Header("Visibility Overrides")]
    [Tooltip("Optional: DarkVision component used only to read overlay sorting order.")]
    [SerializeField] private DarkVision darkVision;

    [Tooltip("Keep instruction UI above darkness by forcing a higher canvas sorting order.")]
    [SerializeField] private bool forceOnTopOfDarkVision = true;

    [Tooltip("Fallback sorting order if DarkVision is missing.")]
    [SerializeField] private int fallbackSortingOrder = 6000;

    [Header("Optional Fade")]
    [Tooltip("Enable a small fade in/out using CanvasGroups (auto-added if missing).")]
    [SerializeField] private bool useFade = true;

    [Tooltip("Fade duration in seconds.")]
    [SerializeField] private float fadeSeconds = 0.25f;

    [Header("Player Control")]
    [Tooltip("Optional: assign your player movement script here to enable/disable it.")]
    [SerializeField] private Behaviour playerMovement;

    [Header("Mobile UI")]
    [Tooltip("Hide the mobile control buttons while the instruction is open, then show them again after closing.")]
    [SerializeField] private bool hideMobileUiWhileInstructionOpen = true;

    [Tooltip("Optional specific mobile canvases to hide. If empty, canvases with MobileSceneBootstrap are used automatically.")]
    [SerializeField] private Canvas[] mobileUiCanvases;

    [Tooltip("Optional specific mobile raycasters to disable while the instruction is open.")]
    [SerializeField] private GraphicRaycaster[] mobileUiRaycasters;

    [Header("Audio")]
    [Tooltip("Click sound played when the Close button is pressed.")]
    [SerializeField] private AudioClip closeClickSfx;
    [Tooltip("Click sound played when the instruction icon is pressed. If empty, the close button sound is used.")]
    [SerializeField] private AudioClip reopenClickSfx;
    [Tooltip("Master volume for the instruction UI SFX.")]
    [Range(0f, 1f)]
    [SerializeField] private float closeClickVolume = 1f;

    private AudioSource _uiAudio;

    private CanvasGroup _canvasGroup;
    private CanvasGroup _closeButtonCanvasGroup;
    private bool _hasRun;
    private bool _isInstructionOpen;
    private bool _isTransitioning;
    private Coroutine _transitionRoutine;
    private Canvas _instructionRootCanvas;
    private Canvas _closeButtonRootCanvas;
    private bool _instructionCanvasAdjusted;
    private bool _closeButtonCanvasAdjusted;
    private bool _instructionOriginalOverrideSorting;
    private bool _closeButtonOriginalOverrideSorting;
    private int _instructionOriginalSortingOrder;
    private int _closeButtonOriginalSortingOrder;
    private Canvas[] _resolvedMobileUiCanvases = new Canvas[0];
    private GraphicRaycaster[] _resolvedMobileUiRaycasters = new GraphicRaycaster[0];
    private bool[] _mobileCanvasOriginalStates = new bool[0];
    private bool[] _mobileRaycasterOriginalStates = new bool[0];

    private void Awake()
    {
        IsInstructionOpen = false;

        // Ensure stable initial state and avoid null refs.
        if (instructionImage != null)
        {
            _canvasGroup = instructionImage.GetComponent<CanvasGroup>();
            if (useFade && _canvasGroup == null)
                _canvasGroup = instructionImage.gameObject.AddComponent<CanvasGroup>();
        }

        if (closeButton != null)
        {
            closeButton.onClick.RemoveListener(OnCloseClicked);
            closeButton.onClick.AddListener(OnCloseClicked);
        }

        // Prepare a dedicated UI audio source for click SFX.
        if (_uiAudio == null)
            _uiAudio = GetComponent<AudioSource>();
        if (_uiAudio == null)
            _uiAudio = gameObject.AddComponent<AudioSource>();
        _uiAudio.playOnAwake = false;
        _uiAudio.loop = false;
        _uiAudio.spatialBlend = 0f;
        _uiAudio.dopplerLevel = 0f;
        _uiAudio.volume = 1f;
        _uiAudio.ignoreListenerPause = true;

        CacheMobileUiReferences();
    }

    private void Start()
    {
        if (_hasRun) return;
        _hasRun = true;

        if (instructionImage == null)
        {
            // If not assigned, don't block gameplay.
            EnablePlayerControl(true);
            return;
        }

        ShowInstruction(useFade);
    }

    private void OnEnable()
    {
        if (closeButton != null)
        {
            closeButton.onClick.RemoveListener(OnCloseClicked);
            closeButton.onClick.AddListener(OnCloseClicked);
        }
    }

    private void OnCloseClicked()
    {
        // While the game is paused, the instruction Close button should be disabled.
        // (This also avoids closing UI while PauseMenu has focus.)
        if (PauseMenu.IsPaused)
            return;

        if (!_isInstructionOpen || _isTransitioning)
            return;

        PlayUi(closeClickSfx);
        HideInstruction(useFade);
    }

    private void ShowInstruction(bool animate)
    {
        if (instructionImage == null)
        {
            EnablePlayerControl(true);
            return;
        }

        if (_transitionRoutine != null)
        {
            StopCoroutine(_transitionRoutine);
            _transitionRoutine = null;
        }

        _transitionRoutine = StartCoroutine(ShowInstructionRoutine(animate));
    }

    private void HideInstruction(bool animate)
    {
        if (_transitionRoutine != null)
        {
            StopCoroutine(_transitionRoutine);
            _transitionRoutine = null;
        }

        _transitionRoutine = StartCoroutine(HideInstructionRoutine(animate));
    }

    private IEnumerator ShowInstructionRoutine(bool animate)
    {
        _isTransitioning = true;
        _isInstructionOpen = true;
        IsInstructionOpen = true;

        PrepareInstructionUiForOpen();

        if (animate && (_canvasGroup != null || _closeButtonCanvasGroup != null))
        {
            if (_canvasGroup != null)
                _canvasGroup.alpha = 0f;

            if (_closeButtonCanvasGroup != null)
                _closeButtonCanvasGroup.alpha = 0f;

            yield return FadeTo(1f, fadeSeconds);
        }
        else
        {
            if (_canvasGroup != null)
                _canvasGroup.alpha = 1f;

            if (_closeButtonCanvasGroup != null)
                _closeButtonCanvasGroup.alpha = 1f;
        }

        _transitionRoutine = null;
        _isTransitioning = false;
    }

    private IEnumerator HideInstructionRoutine(bool animate)
    {
        _isTransitioning = true;

        if (_canvasGroup != null)
        {
            _canvasGroup.interactable = false;
            _canvasGroup.blocksRaycasts = false;
        }

        if (_closeButtonCanvasGroup != null)
        {
            _closeButtonCanvasGroup.interactable = false;
            _closeButtonCanvasGroup.blocksRaycasts = false;
        }

        if (closeButton != null)
            closeButton.interactable = false;

        if (animate && (_canvasGroup != null || _closeButtonCanvasGroup != null))
            yield return FadeTo(0f, fadeSeconds);

        if (closeButton != null)
            closeButton.gameObject.SetActive(false);

        if (instructionImage != null)
            instructionImage.gameObject.SetActive(false);

        _isInstructionOpen = false;
        IsInstructionOpen = false;
        EnablePlayerControl(true);
        SetMobileUiVisible(true);
        RestoreCanvasSorting();

        _transitionRoutine = null;
        _isTransitioning = false;
    }

    private void PrepareInstructionUiForOpen()
    {
        instructionImage.gameObject.SetActive(true);

        if (closeButton != null)
        {
            closeButton.gameObject.SetActive(true);
            closeButton.interactable = !PauseMenu.IsPaused;
        }

        // Prefer fading a parent CanvasGroup (panel/root) if present so the image + close button fade together.
        // If the Close button is a child of the instruction image/panel, it will fade in/out with it.
        if (_canvasGroup == null)
        {
            var cg = instructionImage.GetComponentInParent<CanvasGroup>();
            if (cg != null)
                _canvasGroup = cg;
        }

        if (_canvasGroup != null)
        {
            _canvasGroup.interactable = true;
            _canvasGroup.blocksRaycasts = true;
        }

        if (useFade && closeButton != null)
        {
            bool buttonAlreadyFadesWithMain = _canvasGroup != null &&
                                              closeButton.transform.IsChildOf(_canvasGroup.transform);

            if (!buttonAlreadyFadesWithMain)
            {
                if (_closeButtonCanvasGroup == null)
                    _closeButtonCanvasGroup = closeButton.GetComponent<CanvasGroup>();
                if (_closeButtonCanvasGroup == null)
                    _closeButtonCanvasGroup = closeButton.gameObject.AddComponent<CanvasGroup>();

                _closeButtonCanvasGroup.interactable = true;
                _closeButtonCanvasGroup.blocksRaycasts = true;
            }
            else
            {
                _closeButtonCanvasGroup = null;
            }
        }
        else if (_closeButtonCanvasGroup != null)
        {
            _closeButtonCanvasGroup.interactable = true;
            _closeButtonCanvasGroup.blocksRaycasts = true;
        }

        EnablePlayerControl(false);
        SetMobileUiVisible(false);
        EnsureInstructionOnTop();
    }

    private void CacheMobileUiReferences()
    {
        if (!hideMobileUiWhileInstructionOpen)
        {
            _resolvedMobileUiCanvases = new Canvas[0];
            _resolvedMobileUiRaycasters = new GraphicRaycaster[0];
            _mobileCanvasOriginalStates = new bool[0];
            _mobileRaycasterOriginalStates = new bool[0];
            return;
        }

        List<Canvas> canvasList = new List<Canvas>();
        List<GraphicRaycaster> raycasterList = new List<GraphicRaycaster>();

        if (mobileUiCanvases != null)
        {
            for (int i = 0; i < mobileUiCanvases.Length; i++)
            {
                Canvas candidate = mobileUiCanvases[i];
                if (candidate != null && !canvasList.Contains(candidate))
                    canvasList.Add(candidate);
            }
        }

        if (mobileUiRaycasters != null)
        {
            for (int i = 0; i < mobileUiRaycasters.Length; i++)
            {
                GraphicRaycaster candidate = mobileUiRaycasters[i];
                if (candidate != null && !raycasterList.Contains(candidate))
                    raycasterList.Add(candidate);
            }
        }

        MobileSceneBootstrap[] mobileBootstraps = FindObjectsOfType<MobileSceneBootstrap>();
        for (int i = 0; i < mobileBootstraps.Length; i++)
        {
            MobileSceneBootstrap bootstrap = mobileBootstraps[i];
            if (bootstrap == null)
                continue;

            Canvas canvas = bootstrap.GetComponent<Canvas>();
            if (canvas != null && !canvasList.Contains(canvas))
                canvasList.Add(canvas);

            GraphicRaycaster raycaster = bootstrap.GetComponent<GraphicRaycaster>();
            if (raycaster != null && !raycasterList.Contains(raycaster))
                raycasterList.Add(raycaster);
        }

        _resolvedMobileUiCanvases = canvasList.ToArray();
        _resolvedMobileUiRaycasters = raycasterList.ToArray();
        _mobileCanvasOriginalStates = new bool[_resolvedMobileUiCanvases.Length];
        _mobileRaycasterOriginalStates = new bool[_resolvedMobileUiRaycasters.Length];
    }

    private void SetMobileUiVisible(bool visible)
    {
        if (!hideMobileUiWhileInstructionOpen)
            return;

        for (int i = 0; i < _resolvedMobileUiCanvases.Length; i++)
        {
            Canvas canvas = _resolvedMobileUiCanvases[i];
            if (canvas == null)
                continue;

            if (!visible)
                _mobileCanvasOriginalStates[i] = canvas.enabled;

            canvas.enabled = visible ? _mobileCanvasOriginalStates[i] : false;
        }

        for (int i = 0; i < _resolvedMobileUiRaycasters.Length; i++)
        {
            GraphicRaycaster raycaster = _resolvedMobileUiRaycasters[i];
            if (raycaster == null)
                continue;

            if (!visible)
                _mobileRaycasterOriginalStates[i] = raycaster.enabled;

            raycaster.enabled = visible ? _mobileRaycasterOriginalStates[i] : false;
        }
    }

    private IEnumerator FadeTo(float targetAlpha, float duration)
    {
        if (_canvasGroup == null && _closeButtonCanvasGroup == null)
            yield break;

        if (duration <= 0f)
        {
            if (_canvasGroup != null)
                _canvasGroup.alpha = targetAlpha;

            if (_closeButtonCanvasGroup != null)
                _closeButtonCanvasGroup.alpha = targetAlpha;

            yield break;
        }

        float startAlpha = (_canvasGroup != null) ? _canvasGroup.alpha : targetAlpha;
        float startButtonAlpha = (_closeButtonCanvasGroup != null) ? _closeButtonCanvasGroup.alpha : targetAlpha;
        float t = 0f;

        while (t < duration)
        {
            t += Time.deltaTime;
            float p = Mathf.Clamp01(t / duration);

            if (_canvasGroup != null)
                _canvasGroup.alpha = Mathf.Lerp(startAlpha, targetAlpha, p);

            if (_closeButtonCanvasGroup != null)
                _closeButtonCanvasGroup.alpha = Mathf.Lerp(startButtonAlpha, targetAlpha, p);

            yield return null;
        }

        if (_canvasGroup != null)
            _canvasGroup.alpha = targetAlpha;

        if (_closeButtonCanvasGroup != null)
            _closeButtonCanvasGroup.alpha = targetAlpha;
    }

    private void EnablePlayerControl(bool enabled)
    {
        if (playerMovement != null)
            playerMovement.enabled = enabled;
    }

    private void EnsureInstructionOnTop()
    {
        if (!forceOnTopOfDarkVision)
            return;

        int targetSortingOrder = fallbackSortingOrder + 30;

        if (darkVision == null)
            darkVision = FindObjectOfType<DarkVision>();

        if (darkVision != null)
            targetSortingOrder = Mathf.Max(targetSortingOrder, darkVision.overlaySortingOrder + 30);

        if (instructionImage != null)
        {
            _instructionRootCanvas = instructionImage.canvas;
            if (_instructionRootCanvas != null)
            {
                _instructionOriginalOverrideSorting = _instructionRootCanvas.overrideSorting;
                _instructionOriginalSortingOrder = _instructionRootCanvas.sortingOrder;
                _instructionRootCanvas.overrideSorting = true;
                _instructionRootCanvas.sortingOrder = targetSortingOrder;
                _instructionCanvasAdjusted = true;
            }
        }

        if (closeButton != null)
        {
            _closeButtonRootCanvas = closeButton.GetComponentInParent<Canvas>();
            if (_closeButtonRootCanvas != null && _closeButtonRootCanvas != _instructionRootCanvas)
            {
                _closeButtonOriginalOverrideSorting = _closeButtonRootCanvas.overrideSorting;
                _closeButtonOriginalSortingOrder = _closeButtonRootCanvas.sortingOrder;
                _closeButtonRootCanvas.overrideSorting = true;
                _closeButtonRootCanvas.sortingOrder = targetSortingOrder;
                _closeButtonCanvasAdjusted = true;
            }
        }
    }

    private void RestoreCanvasSorting()
    {
        if (_instructionCanvasAdjusted && _instructionRootCanvas != null)
        {
            _instructionRootCanvas.overrideSorting = _instructionOriginalOverrideSorting;
            _instructionRootCanvas.sortingOrder = _instructionOriginalSortingOrder;
        }

        if (_closeButtonCanvasAdjusted && _closeButtonRootCanvas != null)
        {
            _closeButtonRootCanvas.overrideSorting = _closeButtonOriginalOverrideSorting;
            _closeButtonRootCanvas.sortingOrder = _closeButtonOriginalSortingOrder;
        }

        _instructionCanvasAdjusted = false;
        _closeButtonCanvasAdjusted = false;
    }

    private void Update()
    {
        // Disable the Close button while paused.
        if (closeButton != null)
            closeButton.interactable = !PauseMenu.IsPaused;
    }

    private void OnGUI()
    {
        if (!_hasRun || instructionImage == null || _isTransitioning)
            return;

        if (hideIconWhileInstructionOpen && _isInstructionOpen)
            return;

        Rect iconRect = new Rect(reopenIconOffset.x, reopenIconOffset.y, reopenIconSize.x, reopenIconSize.y);

        if (reopenInstructionIcon != null)
            GUI.DrawTexture(iconRect, reopenInstructionIcon);

        if (PauseMenu.IsPaused)
            return;

        GUIContent reopenButtonContent = reopenInstructionIcon == null
            ? new GUIContent("I")
            : GUIContent.none;
        GUIStyle reopenButtonStyle = reopenInstructionIcon == null
            ? GUI.skin.button
            : GUIStyle.none;

        if (GUI.Button(iconRect, reopenButtonContent, reopenButtonStyle))
        {
            PlayUi(reopenClickSfx != null ? reopenClickSfx : closeClickSfx);
            ShowInstruction(useFade);
        }
    }

    private void PlayUi(AudioClip clip)
    {
        if (clip == null) return;
        if (_uiAudio == null)
        {
            _uiAudio = gameObject.AddComponent<AudioSource>();
            _uiAudio.playOnAwake = false;
            _uiAudio.loop = false;
            _uiAudio.spatialBlend = 0f;
            _uiAudio.dopplerLevel = 0f;
            _uiAudio.volume = 1f;
            _uiAudio.ignoreListenerPause = true;
        }
        _uiAudio.PlayOneShot(clip, Mathf.Clamp01(closeClickVolume));
    }

    private void OnDisable()
    {
        // Safety: if this component gets disabled while instruction is showing,
        // ensure player doesn't remain frozen.
        if (closeButton != null)
            closeButton.onClick.RemoveListener(OnCloseClicked);

        StopAllCoroutines();
        _transitionRoutine = null;
        _isTransitioning = false;
        _isInstructionOpen = false;
        IsInstructionOpen = false;
        EnablePlayerControl(true);
        SetMobileUiVisible(true);
        RestoreCanvasSorting();
    }
}
