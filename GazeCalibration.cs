
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class GazeCalibration : MonoBehaviour
{
    public static GazeCalibration Instance { get; private set; }

    public enum CalibrationMode
    {
        [Tooltip("Like Beam: look at the dot, then click it with the mouse.")]
        ClickOnDot,
        [Tooltip("Old way: just look at the dot; it measures automatically.")]
        AutoDwell
    }

    [Header("Calibration Mode")]
    [Tooltip("ClickOnDot = look at the dot and click it (same as the Beam app). AutoDwell = the old automatic way.")]
    public CalibrationMode mode = CalibrationMode.ClickOnDot;

    [Tooltip("ClickOnDot: the click must land within this many pixels of the dot centre.")]
    [Min(10f)] public float clickRadiusPixels = 70f;
    [Tooltip("ClickOnDot: also accept the Space key instead of a click.")]
    public bool allowSpaceToConfirm = true;
    [Tooltip("ClickOnDot: seconds of gaze BEFORE the click that are used (the eyes are already on the dot).")]
    [Min(0.05f)] public float preClickWindow = 0.4f;
    [Tooltip("ClickOnDot: seconds of gaze collected AFTER the click.")]
    [Min(0f)] public float postClickTime = 0.35f;
    [Tooltip("ClickOnDot: clicks earlier than this after a dot appears are ignored (stops double clicks skipping dots).")]
    [Min(0f)] public float minTimeBeforeClick = 0.3f;
    [Tooltip("ClickOnDot: show the mouse cursor while calibrating.")]
    public bool showCursorWhileCalibrating = true;

    [Tooltip("Start calibrating automatically when the scene starts.")]
    public bool autoStart = true;

    [Tooltip("Distance of the corner dots from the screen edge (fraction of width/height).")]
    [Range(0.03f, 0.3f)]
    public float margin = 0.1f;

    [Tooltip("Seconds to let the eyes settle on a dot before measuring.")]
    public float settleTime = 1.0f;

    [Tooltip("Seconds of VALID gaze to collect per dot.")]
    public float sampleTime = 1.2f;

    [Tooltip("Give up on a dot after this many seconds.")]
    public float maxWaitPerDot = 6f;
    [Min(0f)] public float statusDisplayDuration = 3f;
    [Header("Calibration Target Feedback")]
    [Min(0.05f)] public float targetShrinkTime = 0.65f;
    [Range(0.2f, 1f)] public float targetMinimumScale = 0.5f;
    
    [Min(1f)] public float targetGazeRadiusPixels = 90f;

    [Tooltip("Show a recalibration button after successful calibration.")]
    public bool alwaysShowButton = true;

    [Tooltip("Show the on-screen recalibration button.")]
    public bool showRecalibrateButton = false;
    [Tooltip("Keep the R key shortcut available while the on-screen recalibrate button stays hidden.")]
    public bool allowKeyboardRecalibration = true;

    public bool IsRunning { get; private set; }
    public bool HasFailed { get; private set; }
    public string StatusText { get; private set; } = "";
    public float LastErrorPixels { get; private set; }

    private Vector2[] points;
    private int currentPoint = -1;
    private float phaseProgress;
    private string message = "";
    private float statusUntil;
    private Vector3 targetBaseScale = Vector3.one;
    private float targetGazeDwell;


    [Header("Look")]
    [Tooltip("Colour of the full-screen background behind the dots. Alpha 1 = solid (the story is hidden while calibrating).")]
    public Color backgroundColor = new Color(0f, 0f, 0f, 1f);
    [Tooltip("Use Background Color above. Untick to keep the colour set on the CalibrationOverlay Image.")]
    public bool applyBackgroundColor = true;
    [Tooltip("Edit mode only: show the calibration screen with the target in the middle, so you can select and edit " +
             "CalibrationTarget (size, colour, sprite, TargetCenter) in the Hierarchy / Scene view. Untick when done.")]
    public bool previewInEditor = false;

    [Header("Editable Scene UI")]
    public GameObject calibrationOverlay;
    public RectTransform calibrationTarget;

    public TMP_Text calibrationMessage;
    public GameObject calibrationStatusPanel;
    public TMP_Text calibrationStatusText;
    public Button recalibrateButton;
    [Tooltip("Recalibrate is shown only while the interactive storybook panel is open.")]
    public GameObject interactiveBookPagePanel;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        ApplyBackgroundColor();
        if (calibrationTarget != null) targetBaseScale = calibrationTarget.localScale;
        if (recalibrateButton != null)
        {
            recalibrateButton.onClick.RemoveListener(StartCalibration);
            recalibrateButton.onClick.AddListener(StartCalibration);
        }
        RefreshSceneUI();
    }
    private void Start()
    {
        if (autoStart)
            StartCalibration();
    }

    private void Update()
    {
        UpdateCalibrationTargetShrink();
        if (!IsRunning && allowKeyboardRecalibration && CalibrationInput.RPressedThisFrame())
            StartCalibration();
        RefreshSceneUI();
    }
    private void ApplyBackgroundColor()
    {
        if (!applyBackgroundColor || calibrationOverlay == null) return;
        Image bg = calibrationOverlay.GetComponent<Image>();
        if (bg != null) bg.color = backgroundColor;
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        if (Application.isPlaying) return;
        // SetActive is not allowed inside OnValidate, so do it right after.
        UnityEditor.EditorApplication.delayCall += ApplyEditorPreview;
    }

    private void ApplyEditorPreview()
    {
        if (this == null || Application.isPlaying) return;
        ApplyBackgroundColor();
        if (calibrationOverlay != null && calibrationOverlay.activeSelf != previewInEditor)
            calibrationOverlay.SetActive(previewInEditor);
        if (previewInEditor && calibrationTarget != null)
        {
            calibrationTarget.gameObject.SetActive(true);
            calibrationTarget.anchorMin = new Vector2(0.5f, 0.5f);
            calibrationTarget.anchorMax = new Vector2(0.5f, 0.5f);
            calibrationTarget.anchoredPosition = Vector2.zero;
        }
        if (previewInEditor && calibrationMessage != null && string.IsNullOrEmpty(calibrationMessage.text))
            calibrationMessage.text = "Look at the dot and click it (1/5)";
    }
#endif

    private void RefreshSceneUI()
    {
        if (calibrationOverlay != null) calibrationOverlay.SetActive(IsRunning);
        if (calibrationMessage != null) calibrationMessage.text = IsRunning ? message : "";
        if (calibrationTarget != null)
        {
            bool visible = IsRunning && currentPoint >= 0 && points != null;
            calibrationTarget.gameObject.SetActive(visible);
            if (visible)
            {
                Vector2 p = points[currentPoint];
                Vector2 anchor = new Vector2(p.x, 1f - p.y);
                calibrationTarget.anchorMin = anchor;
                calibrationTarget.anchorMax = anchor;
                calibrationTarget.anchoredPosition = Vector2.zero;
            }
        }
        bool showStatus = !IsRunning && !string.IsNullOrEmpty(StatusText) && Time.unscaledTime < statusUntil;
        if (calibrationStatusPanel != null) calibrationStatusPanel.SetActive(showStatus);
        if (calibrationStatusText != null) calibrationStatusText.text = showStatus ? StatusText : "";
        bool showButton = showRecalibrateButton && !IsRunning && (HasFailed || alwaysShowButton) && interactiveBookPagePanel != null && interactiveBookPagePanel.activeInHierarchy;
        if (recalibrateButton != null) recalibrateButton.gameObject.SetActive(showButton);
    }



    private void UpdateCalibrationTargetShrink()
    {
        if (calibrationTarget == null) return;
        if (!IsRunning || points == null || currentPoint < 0 || currentPoint >= points.Length)
        {
            calibrationTarget.localScale = targetBaseScale;
            return;
        }

        GazeInputMapper mapper = GazeInputMapper.Instance;
        if (mapper == null || !mapper.IsValid)
        {
            targetGazeDwell = 0f;
            calibrationTarget.localScale = targetBaseScale;
            return;
        }

        Canvas targetCanvas = calibrationTarget.GetComponentInParent<Canvas>();
        Camera targetCamera = targetCanvas != null && targetCanvas.renderMode != RenderMode.ScreenSpaceOverlay
            ? targetCanvas.worldCamera
            : null;
        Vector2 expected = RectTransformUtility.WorldToScreenPoint(targetCamera, calibrationTarget.position);
        if (Vector2.Distance(mapper.ScreenPosition, expected) <= targetGazeRadiusPixels)
            targetGazeDwell += Time.unscaledDeltaTime;
        else
            targetGazeDwell = Mathf.MoveTowards(targetGazeDwell, 0f, Time.unscaledDeltaTime * 2f);

        float progress = Mathf.SmoothStep(0f, 1f,
            Mathf.Clamp01(targetGazeDwell / Mathf.Max(0.05f, targetShrinkTime)));
        calibrationTarget.localScale = targetBaseScale * Mathf.Lerp(1f, targetMinimumScale, progress);
    }

    private void OnDisable()
    {
        if (calibrationTarget != null) calibrationTarget.localScale = targetBaseScale;
        IsRunning = false;
        RefreshSceneUI();
    }
    public void ResetSession()
    {
        StopAllCoroutines();
        IsRunning = false;
        HasFailed = false;
        StatusText = "";
        statusUntil = 0f;
        points = null;
        currentPoint = -1;
        targetGazeDwell = 0f;
        
        if (calibrationTarget != null)
        {
            if (calibrationTarget != null) calibrationTarget.localScale = targetBaseScale;
            calibrationTarget.gameObject.SetActive(false);
        }
        if (GazeInputMapper.Instance != null) GazeInputMapper.Instance.ClearCalibration();
        RefreshSceneUI();
    }

    [ContextMenu("Start Calibration")]
    public void StartCalibration()
    {
        if (IsRunning)
            return;

        StopAllCoroutines();

        HasFailed = false;
        StatusText = "";
        LastErrorPixels = 0f;

        StartCoroutine(Run());
    }

    private IEnumerator Run()
    {
        IsRunning = true;

        GazeInputMapper mapper = GazeInputMapper.Instance;

        if (mapper == null)
        {
            Finish("No GazeInputMapper in the scene.");
            yield break;
        }

        points = new[]
        {
            new Vector2(margin, margin),
            new Vector2(1f - margin, margin),
            new Vector2(1f - margin, 1f - margin),
            new Vector2(margin, 1f - margin),
            new Vector2(0.5f, 0.5f)
        };

        currentPoint = -1;
        message = "Waiting for the eye tracker...";

        while (!mapper.IsValid)
            yield return null;

        var measuredX = new List<float>();
        var measuredY = new List<float>();
        var targetX = new List<float>();
        var targetY = new List<float>();

        bool cursorWasVisible = Cursor.visible;
        if (mode == CalibrationMode.ClickOnDot && showCursorWhileCalibrating) Cursor.visible = true;

        for (int i = 0; i < points.Length; i++)
        {
            currentPoint = i;

            if (mode == CalibrationMode.ClickOnDot)
            {
                targetGazeDwell = 0f;
                if (calibrationTarget != null) calibrationTarget.localScale = targetBaseScale;
                List<Vector2> clickSamples = null;
                yield return StartCoroutine(CollectDotByClick(mapper, i, result => clickSamples = result));

                Vector2 clickMean;
                int clickCount;
                GetRobustGazeMean(clickSamples, out clickMean, out clickCount);
                measuredX.Add(clickMean.x);
                measuredY.Add(clickMean.y);
                targetX.Add(points[i].x * Screen.width);
                targetY.Add((1f - points[i].y) * Screen.height);
                continue;
            }
            
            targetGazeDwell = 0f;
            if (calibrationTarget != null) calibrationTarget.localScale = targetBaseScale;

            message = "Look at the dot (" + (i + 1) + "/" + points.Length +
                      ") and keep your head still";


            float total = settleTime + sampleTime;
            float t = 0f;

            while (t < settleTime)
            {
                t += Time.unscaledDeltaTime;
                phaseProgress = Mathf.Clamp01(t / total);
                yield return null;
            }

            var samples = new List<Vector2>();
            int frames = 0;
            float validTime = 0f;
            float elapsed = 0f;

            while (validTime < sampleTime && elapsed < maxWaitPerDot)
            {
                float dt = Time.unscaledDeltaTime;
                elapsed += dt;
                frames++;

                if (mapper.IsValid)
                {
                    validTime += dt;
                    samples.Add(mapper.RawBeamPixels);
                }

                phaseProgress = Mathf.Clamp01(
                    (settleTime + validTime) / total
                );

                yield return null;
            }

            if (samples.Count < 3)
            {
                Finish(
                    "Calibration failed at dot " + (i + 1) +
                    ": " + samples.Count + " valid gaze frames out of " +
                    frames + " frames in " + elapsed.ToString("F1") + " s"
                );

                yield break;
            }

            Vector2 stableMean;
            int stableCount;
            GetRobustGazeMean(samples, out stableMean, out stableCount);
            if (stableCount < 3)
            {
                Finish("Calibration failed at dot " + (i + 1) +
                    ": gaze was too unstable. Keep your head still and try again.");
                yield break;
            }

            measuredX.Add(stableMean.x);
            measuredY.Add(stableMean.y);

            targetX.Add(points[i].x * Screen.width);
            targetY.Add((1f - points[i].y) * Screen.height);
        }

        if (mode == CalibrationMode.ClickOnDot && showCursorWhileCalibrating) Cursor.visible = cursorWasVisible;

        float ax, bx, ay, by;

        if (!Fit(measuredX, targetX, out ax, out bx) ||
            !Fit(measuredY, targetY, out ay, out by))
        {
            Finish("Calibration failed: the gaze barely moved between dots. Try again.");
            yield break;
        }

        if (ax <= 0.05f || Mathf.Abs(ay) < 0.05f)
        {
            Finish("Calibration failed: the gaze did not follow the dots. Try again.");
            yield break;
        }

        float sumSq = 0f;

        for (int i = 0; i < measuredX.Count; i++)
        {
            float ex = ax * measuredX[i] + bx - targetX[i];
            float ey = ay * measuredY[i] + by - targetY[i];

            sumSq += ex * ex + ey * ey;
        }

        LastErrorPixels = Mathf.Sqrt(sumSq / measuredX.Count);

        mapper.SetCalibration(ax, bx, ay, by);

        string warn = LastErrorPixels > 0.12f * Screen.height
            ? " (high error: consider calibrating again)"
            : "";

        Finish(
            "Calibrated. Average error at the dots: " +
            LastErrorPixels.ToString("F0") + " px" + warn,
            false
        );
    }

    // ClickOnDot: wait until the reader clicks the dot (or presses Space) while looking at it.
    // Uses the gaze from just before the click plus a short moment after it.
    // A click that misses the dot, or with no gaze data, keeps the same dot so the reader can try again.
    private IEnumerator CollectDotByClick(GazeInputMapper mapper, int index, System.Action<List<Vector2>> done)
    {
        string baseMessage = "Look at the dot and click it (" + (index + 1) + "/" + points.Length + ")";
        message = baseMessage;
        var history = new List<KeyValuePair<float, Vector2>>();
        float shownAt = Time.unscaledTime;

        while (true)
        {
            float now = Time.unscaledTime;
            if (mapper.IsValid) history.Add(new KeyValuePair<float, Vector2>(now, mapper.RawBeamPixels));
            while (history.Count > 0 && history[0].Key < now - preClickWindow) history.RemoveAt(0);

            bool clicked = CalibrationInput.MouseClickedThisFrame();
            bool spaced = allowSpaceToConfirm && CalibrationInput.SpacePressedThisFrame();

            if ((clicked || spaced) && now - shownAt >= minTimeBeforeClick)
            {
                Vector2 dot = new Vector2(points[index].x * Screen.width, (1f - points[index].y) * Screen.height);
                bool onDot = spaced || Vector2.Distance(CalibrationInput.MousePosition(), dot) <= clickRadiusPixels;

                if (!onDot)
                {
                    message = baseMessage + "\nClick right on the dot";
                }
                else
                {
                    var samples = new List<Vector2>();
                    for (int k = 0; k < history.Count; k++) samples.Add(history[k].Value);

                    // Feedback: shrink the dot while the last samples are taken.
                    float t = 0f;
                    while (t < postClickTime)
                    {
                        t += Time.unscaledDeltaTime;
                        if (calibrationTarget != null)
                            calibrationTarget.localScale = targetBaseScale *
                                Mathf.Lerp(1f, targetMinimumScale, Mathf.Clamp01(t / Mathf.Max(0.01f, postClickTime)));
                        if (mapper.IsValid) samples.Add(mapper.RawBeamPixels);
                        yield return null;
                    }
                    if (calibrationTarget != null) calibrationTarget.localScale = targetBaseScale;

                    Vector2 m;
                    int stable;
                    if (samples.Count >= 3)
                    {
                        GetRobustGazeMean(samples, out m, out stable);
                        if (stable >= 3)
                        {
                            done(samples);
                            yield break;
                        }
                    }

                    message = baseMessage + "\nThe tracker could not see your eyes. Look at the dot and click again";
                    history.Clear();
                    shownAt = Time.unscaledTime;
                }
            }

            yield return null;
        }
    }

    private void Finish(string text, bool failed = true)
    {
        IsRunning = false;
        currentPoint = -1;

        StatusText = text;
        HasFailed = failed;

        statusUntil = Time.unscaledTime + Mathf.Max(0f, statusDisplayDuration);
        Debug.Log("[Gaze] " + text);
    }

    // Reject isolated gaze spikes before fitting the screen mapping.
    // A coordinate-wise median gives a robust center; radial MAD rejects outliers
    // while retaining normal tracker jitter around the fixation.
    private static void GetRobustGazeMean(List<Vector2> samples, out Vector2 mean, out int acceptedCount)
    {
        var xs = new List<float>(samples.Count);
        var ys = new List<float>(samples.Count);
        for (int i = 0; i < samples.Count; i++)
        {
            xs.Add(samples[i].x);
            ys.Add(samples[i].y);
        }

        float medianX = Median(xs);
        float medianY = Median(ys);
        Vector2 center = new Vector2(medianX, medianY);

        var distances = new List<float>(samples.Count);
        for (int i = 0; i < samples.Count; i++)
            distances.Add(Vector2.Distance(samples[i], center));

        float medianDistance = Median(distances);
        var deviations = new List<float>(distances.Count);
        for (int i = 0; i < distances.Count; i++)
            deviations.Add(Mathf.Abs(distances[i] - medianDistance));

        // 1.4826 converts median absolute deviation to a standard-deviation estimate.
        float threshold = medianDistance + Mathf.Max(25f, 3f * 1.4826f * Median(deviations));
        Vector2 sum = Vector2.zero;
        acceptedCount = 0;

        for (int i = 0; i < samples.Count; i++)
        {
            if (Vector2.Distance(samples[i], center) <= threshold)
            {
                sum += samples[i];
                acceptedCount++;
            }
        }

        mean = acceptedCount > 0 ? sum / acceptedCount : center;
    }

    private static float Median(List<float> values)
    {
        var sorted = new List<float>(values);
        sorted.Sort();
        int middle = sorted.Count / 2;
        return sorted.Count % 2 == 0
            ? (sorted[middle - 1] + sorted[middle]) * 0.5f
            : sorted[middle];
    }

    private static bool Fit(
        List<float> measured,
        List<float> target,
        out float a,
        out float b)
    {
        int n = measured.Count;

        float mm = 0f;
        float mt = 0f;

        for (int i = 0; i < n; i++)
        {
            mm += measured[i];
            mt += target[i];
        }

        mm /= n;
        mt /= n;

        float cov = 0f;
        float var = 0f;

        for (int i = 0; i < n; i++)
        {
            cov += (measured[i] - mm) * (target[i] - mt);
            var += (measured[i] - mm) * (measured[i] - mm);
        }

        if (var < 25f)
        {
            a = 0f;
            b = 0f;
            return false;
        }

        a = cov / var;
        b = mt - a * mm;

        return true;
    }

    private void OnDestroy()
    {
        if (recalibrateButton != null) recalibrateButton.onClick.RemoveListener(StartCalibration);
        if (Instance == this) Instance = null;
    }
}


/// <summary>Mouse / Space / R input for calibration that works with either input system.</summary>
internal static class CalibrationInput
{
    public static bool MouseClickedThisFrame()
    {
#if ENABLE_INPUT_SYSTEM
        var m = UnityEngine.InputSystem.Mouse.current;
        return m != null && m.leftButton.wasPressedThisFrame;
#elif ENABLE_LEGACY_INPUT_MANAGER
        return Input.GetMouseButtonDown(0);
#else
        return false;
#endif
    }

    public static Vector2 MousePosition()
    {
#if ENABLE_INPUT_SYSTEM
        var m = UnityEngine.InputSystem.Mouse.current;
        return m != null ? m.position.ReadValue() : Vector2.zero;
#elif ENABLE_LEGACY_INPUT_MANAGER
        return Input.mousePosition;
#else
        return Vector2.zero;
#endif
    }

    public static bool SpacePressedThisFrame()
    {
#if ENABLE_INPUT_SYSTEM
        var kb = UnityEngine.InputSystem.Keyboard.current;
        return kb != null && kb.spaceKey.wasPressedThisFrame;
#elif ENABLE_LEGACY_INPUT_MANAGER
        return Input.GetKeyDown(KeyCode.Space);
#else
        return false;
#endif
    }

    public static bool RPressedThisFrame()
    {
#if ENABLE_INPUT_SYSTEM
        var kb = UnityEngine.InputSystem.Keyboard.current;
        return kb != null && kb.rKey.wasPressedThisFrame;
#elif ENABLE_LEGACY_INPUT_MANAGER
        return Input.GetKeyDown(KeyCode.R);
#else
        return false;
#endif
    }
}
