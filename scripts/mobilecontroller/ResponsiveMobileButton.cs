using UnityEngine;
using UnityEngine.UI;

[ExecuteAlways]
[DisallowMultipleComponent]
[RequireComponent(typeof(RectTransform))]
public class ResponsiveMobileButton : MonoBehaviour
{
    public enum AnchorPreset
    {
        KeepCurrent,
        BottomRight,
        TopRight,
        BottomLeft,
        TopLeft
    }

    public enum SizeScaleMode
    {
        Width,
        Height,
        ShortestSide,
        LongestSide,
        MatchCanvasScale
    }

    private enum AnchorSide
    {
        Center,
        Left,
        Right,
        Bottom,
        Top
    }

    [Header("Reference Layout")]
    [Tooltip("Reference resolution that matches the Canvas Scaler setup.")]
    [SerializeField] private Vector2 referenceResolution = new Vector2(1080f, 1920f);

    [Tooltip("Button size authored for the reference resolution.")]
    [SerializeField] private Vector2 referenceSize;

    [Tooltip("Optional anchor preset to keep the button pinned to one corner.")]
    [SerializeField] private AnchorPreset anchorPreset = AnchorPreset.KeepCurrent;

    [Header("Responsive Scaling")]
    [Tooltip("Chooses whether the button responds to screen width, height, or a blended scale.")]
    [SerializeField] private SizeScaleMode sizeScaleMode = SizeScaleMode.Width;

    [Tooltip("If enabled, the script can nudge the button inside the safe area. Leave this off to keep the exact authored position.")]
    [SerializeField] private bool fitInsideSafeArea;

    [Tooltip("Extra multiplier on top of the responsive size.")]
    [Range(0.5f, 2f)]
    [SerializeField] private float extraScale = 1f;

    [Tooltip("Smallest allowed button size in canvas units.")]
    [SerializeField] private Vector2 minimumSize = new Vector2(150f, 100f);

    [Tooltip("Largest allowed button size in canvas units.")]
    [SerializeField] private Vector2 maximumSize = new Vector2(260f, 190f);

    private RectTransform rectTransform;
    private Canvas rootCanvas;
    private int lastScreenWidth = -1;
    private int lastScreenHeight = -1;
    private Rect lastSafeArea = new Rect(-1f, -1f, -1f, -1f);
    private float lastCanvasScaleFactor = -1f;

    private void Reset()
    {
        CacheReferences();
        InferAnchorPreset();
        CaptureCurrentLayout();
        ApplyLayout();
        StoreScreenState();
    }

    private void Awake()
    {
        CacheReferences();
    }

    private void OnEnable()
    {
        CacheReferences();
        ApplyLayout();
        StoreScreenState();
    }

    private void Start()
    {
        ApplyLayout();
        StoreScreenState();
    }

    private void LateUpdate()
    {
        if (!isActiveAndEnabled)
            return;

        if (!HasScreenStateChanged())
            return;

        ApplyLayout();
        StoreScreenState();
    }

    private void OnRectTransformDimensionsChange()
    {
        if (!isActiveAndEnabled)
            return;

        ApplyLayout();
        StoreScreenState();
    }

    private void OnValidate()
    {
        if (referenceResolution.x <= 0f)
            referenceResolution.x = 1080f;

        if (referenceResolution.y <= 0f)
            referenceResolution.y = 1920f;

        minimumSize.x = Mathf.Max(1f, minimumSize.x);
        minimumSize.y = Mathf.Max(1f, minimumSize.y);
        maximumSize.x = Mathf.Max(minimumSize.x, maximumSize.x);
        maximumSize.y = Mathf.Max(minimumSize.y, maximumSize.y);

        CacheReferences();

        if (!Application.isPlaying)
        {
            ApplyLayout();
            StoreScreenState();
        }
    }

    [ContextMenu("Capture Current Layout")]
    public void CaptureCurrentLayout()
    {
        CacheReferences();
        if (rectTransform == null)
            return;

        referenceSize = rectTransform.sizeDelta;
    }

    public void Configure(Vector2 newReferenceResolution, SizeScaleMode newScaleMode, AnchorPreset newAnchorPreset, bool captureCurrentLayout)
    {
        referenceResolution = newReferenceResolution;
        sizeScaleMode = newScaleMode;
        anchorPreset = newAnchorPreset;

        if (captureCurrentLayout)
            CaptureCurrentLayout();

        ApplyLayout();
        StoreScreenState();
    }

    public void RefreshLayout()
    {
        CacheReferences();
        ApplyLayout();
        StoreScreenState();
    }

    private void CacheReferences()
    {
        if (rectTransform == null)
            rectTransform = GetComponent<RectTransform>();

        if (rootCanvas == null)
        {
            Canvas canvas = GetComponentInParent<Canvas>();
            if (canvas != null)
                rootCanvas = canvas.rootCanvas;
        }
    }

    private void ApplyLayout()
    {
        CacheReferences();
        if (rectTransform == null)
            return;

        if (referenceSize.x <= 0f || referenceSize.y <= 0f)
            return;

        ApplyAnchorPreset();

        float canvasScaleFactor = Mathf.Max(0.0001f, GetCanvasScaleFactor());
        Rect safeArea = fitInsideSafeArea ? Screen.safeArea : new Rect(0f, 0f, Screen.width, Screen.height);

        float effectiveWidth = safeArea.width / canvasScaleFactor;
        float effectiveHeight = safeArea.height / canvasScaleFactor;
        if (effectiveWidth <= 0f || effectiveHeight <= 0f)
            return;

        float scale = GetResponsiveScale(effectiveWidth, effectiveHeight) * extraScale;
        Vector2 targetSize = referenceSize * scale;
        targetSize.x = Mathf.Clamp(targetSize.x, minimumSize.x, maximumSize.x);
        targetSize.y = Mathf.Clamp(targetSize.y, minimumSize.y, maximumSize.y);

        rectTransform.sizeDelta = targetSize;

        if (fitInsideSafeArea)
            rectTransform.anchoredPosition = GetSafeAreaClampedPosition(targetSize, safeArea, canvasScaleFactor);
    }

    private float GetResponsiveScale(float effectiveWidth, float effectiveHeight)
    {
        float widthScale = effectiveWidth / referenceResolution.x;
        float heightScale = effectiveHeight / referenceResolution.y;

        switch (sizeScaleMode)
        {
            case SizeScaleMode.Height:
                return heightScale;

            case SizeScaleMode.ShortestSide:
                return Mathf.Min(widthScale, heightScale);

            case SizeScaleMode.LongestSide:
                return Mathf.Max(widthScale, heightScale);

            case SizeScaleMode.MatchCanvasScale:
                return GetMatchedScale(widthScale, heightScale);

            default:
                return widthScale;
        }
    }

    private float GetMatchedScale(float widthScale, float heightScale)
    {
        float match = 0.5f;

        if (rootCanvas != null)
        {
            CanvasScaler scaler = rootCanvas.GetComponent<CanvasScaler>();
            if (scaler != null)
                match = scaler.matchWidthOrHeight;
        }

        float logWidth = Mathf.Log(Mathf.Max(0.0001f, widthScale), 2f);
        float logHeight = Mathf.Log(Mathf.Max(0.0001f, heightScale), 2f);
        return Mathf.Pow(2f, Mathf.Lerp(logWidth, logHeight, Mathf.Clamp01(match)));
    }

    private Vector2 GetSafeAreaClampedPosition(Vector2 currentSize, Rect safeArea, float canvasScaleFactor)
    {
        Vector2 anchoredPosition = rectTransform.anchoredPosition;

        float safeLeftInset = safeArea.xMin / canvasScaleFactor;
        float safeRightInset = (Screen.width - safeArea.xMax) / canvasScaleFactor;
        float safeBottomInset = safeArea.yMin / canvasScaleFactor;
        float safeTopInset = (Screen.height - safeArea.yMax) / canvasScaleFactor;

        AnchorSide horizontalSide = GetHorizontalAnchorSide();
        if (horizontalSide == AnchorSide.Left)
        {
            float minX = safeLeftInset + currentSize.x * rectTransform.pivot.x;
            anchoredPosition.x = Mathf.Max(anchoredPosition.x, minX);
        }
        else if (horizontalSide == AnchorSide.Right)
        {
            float maxX = -(safeRightInset + currentSize.x * (1f - rectTransform.pivot.x));
            anchoredPosition.x = Mathf.Min(anchoredPosition.x, maxX);
        }

        AnchorSide verticalSide = GetVerticalAnchorSide();
        if (verticalSide == AnchorSide.Bottom)
        {
            float minY = safeBottomInset + currentSize.y * rectTransform.pivot.y;
            anchoredPosition.y = Mathf.Max(anchoredPosition.y, minY);
        }
        else if (verticalSide == AnchorSide.Top)
        {
            float maxY = -(safeTopInset + currentSize.y * (1f - rectTransform.pivot.y));
            anchoredPosition.y = Mathf.Min(anchoredPosition.y, maxY);
        }

        return anchoredPosition;
    }

    private void ApplyAnchorPreset()
    {
        if (rectTransform == null)
            return;

        switch (anchorPreset)
        {
            case AnchorPreset.BottomRight:
                rectTransform.anchorMin = new Vector2(1f, 0f);
                rectTransform.anchorMax = new Vector2(1f, 0f);
                break;

            case AnchorPreset.TopRight:
                rectTransform.anchorMin = new Vector2(1f, 1f);
                rectTransform.anchorMax = new Vector2(1f, 1f);
                break;

            case AnchorPreset.BottomLeft:
                rectTransform.anchorMin = new Vector2(0f, 0f);
                rectTransform.anchorMax = new Vector2(0f, 0f);
                break;

            case AnchorPreset.TopLeft:
                rectTransform.anchorMin = new Vector2(0f, 1f);
                rectTransform.anchorMax = new Vector2(0f, 1f);
                break;
        }
    }

    private void InferAnchorPreset()
    {
        if (rectTransform == null)
            return;

        if (Approximately(rectTransform.anchorMin, new Vector2(1f, 0f)) &&
            Approximately(rectTransform.anchorMax, new Vector2(1f, 0f)))
        {
            anchorPreset = AnchorPreset.BottomRight;
        }
        else if (Approximately(rectTransform.anchorMin, new Vector2(1f, 1f)) &&
                 Approximately(rectTransform.anchorMax, new Vector2(1f, 1f)))
        {
            anchorPreset = AnchorPreset.TopRight;
        }
        else if (Approximately(rectTransform.anchorMin, new Vector2(0f, 0f)) &&
                 Approximately(rectTransform.anchorMax, new Vector2(0f, 0f)))
        {
            anchorPreset = AnchorPreset.BottomLeft;
        }
        else if (Approximately(rectTransform.anchorMin, new Vector2(0f, 1f)) &&
                 Approximately(rectTransform.anchorMax, new Vector2(0f, 1f)))
        {
            anchorPreset = AnchorPreset.TopLeft;
        }
    }

    private AnchorSide GetHorizontalAnchorSide()
    {
        float anchorX = (rectTransform.anchorMin.x + rectTransform.anchorMax.x) * 0.5f;

        if (anchorX <= 0.01f)
            return AnchorSide.Left;

        if (anchorX >= 0.99f)
            return AnchorSide.Right;

        return AnchorSide.Center;
    }

    private AnchorSide GetVerticalAnchorSide()
    {
        float anchorY = (rectTransform.anchorMin.y + rectTransform.anchorMax.y) * 0.5f;

        if (anchorY <= 0.01f)
            return AnchorSide.Bottom;

        if (anchorY >= 0.99f)
            return AnchorSide.Top;

        return AnchorSide.Center;
    }

    private float GetCanvasScaleFactor()
    {
        CacheReferences();
        return rootCanvas != null ? rootCanvas.scaleFactor : 1f;
    }

    private bool HasScreenStateChanged()
    {
        Rect currentSafeArea = fitInsideSafeArea ? Screen.safeArea : new Rect(0f, 0f, Screen.width, Screen.height);
        float currentScaleFactor = GetCanvasScaleFactor();

        return lastScreenWidth != Screen.width ||
               lastScreenHeight != Screen.height ||
               !Approximately(lastSafeArea.position, currentSafeArea.position) ||
               !Approximately(lastSafeArea.size, currentSafeArea.size) ||
               !Mathf.Approximately(lastCanvasScaleFactor, currentScaleFactor);
    }

    private void StoreScreenState()
    {
        lastScreenWidth = Screen.width;
        lastScreenHeight = Screen.height;
        lastSafeArea = fitInsideSafeArea ? Screen.safeArea : new Rect(0f, 0f, Screen.width, Screen.height);
        lastCanvasScaleFactor = GetCanvasScaleFactor();
    }

    private static bool Approximately(Vector2 a, Vector2 b)
    {
        return Mathf.Abs(a.x - b.x) < 0.001f && Mathf.Abs(a.y - b.y) < 0.001f;
    }
}
