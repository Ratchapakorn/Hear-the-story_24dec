using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// Gates gaze tracking behind an explicit, per-session reader choice.
/// The story remains usable when consent is declined.
/// </summary>
public class ReaderConsentController : MonoBehaviour
{
    public static ReaderConsentController Instance { get; private set; }

    [Header("Reader")]
    public AIReadingController reader;

    public bool TrackingEnabled { get; private set; }
    public bool UseChineseLanguage { get { return useChineseLanguage; } }

    private bool consentOpen;
    private bool tutorialOpen;
    private bool hasDecision;
    private bool consentGranted;
    private bool useChineseLanguage;
    private bool readerWasActive;
    private bool calibrationPending;
    private CanvasGroup blockedReaderGroup;
    private bool readerGroupWasInteractable;
    private bool readerGroupBlockedRaycasts;
    [Header("Editable Scene UI")]
    public GameObject consentPanel;
    public GameObject consentPanelChinese;
    [Tooltip("The selected book's existing reader panel. The book text and Scroll View remain unchanged.")]
    public GameObject storyPanel;
    public GameObject tutorialPanel;
    public GameObject englishTutorialCard;
    public GameObject chineseTutorialCard;
    public TMP_Text consentTitle;
    public TMP_Text consentBody;
    public TMP_Text consentTitleChinese;
    public TMP_Text consentBodyChinese;
    public TMP_Text tutorialTitle;
    public TMP_Text tutorialBody;
    public Button agreeButton;
    public Button declineButton;
    public Button chineseAgreeButton;
    public Button chineseDeclineButton;
    public Button beginCalibrationButton;
    public Button skipCalibrationButton;
    public Button consentLanguageButton;
    public Button tutorialLanguageButton;
    public Button chineseBeginCalibrationButton;
    public Button chineseSkipCalibrationButton;

    private const string ConsentText =
        "When enabled, this application connects to Beam Eye Tracker and uses live gaze-position data to calibrate the display and activate gaze-controlled story interactions. Calibration asks you to look at several on-screen points. Gaze data is used to operate this experience. Beam Eye Tracker software may process data under its own privacy terms. You may turn eye tracking off at any time.\n\n" +
        "If you disagree, calibration and eye tracking remain off. You can still read the story with standard controls. You may opt in later using the Eye Tracking button.";

    private const string CalibrationInstructions =
        "Calibration will show five targets in sequence: top-left, top-right, bottom-right, bottom-left, then the center.\n\n" +
        "Sit comfortably and keep your head still. Move only your eyes to each target. Look at the dot, then click on it with the mouse (or press Space) while you keep looking at it. Keep your face visible to the tracker.\n\n" +
        "When you are ready, choose Begin Calibration. You can continue reading without gaze controls by choosing Not Now.";

    private const string ConsentTextChinese =
        "啟用後，本應用程式會連線至 Beam Eye Tracker，使用即時視線位置資料校準螢幕，並啟動故事中的視線互動功能。校準時，系統會請您依序注視螢幕上的幾個目標點。視線資料會用於操作本體驗；Beam Eye Tracker 軟體可能依其自身的隱私條款處理資料。您可以隨時關閉眼動追蹤。\n\n" +
        "若不同意，眼動追蹤與校準將保持關閉。您仍可使用一般控制方式閱讀故事。之後可透過「眼動追蹤」按鈕選擇啟用。";

    private const string CalibrationInstructionsChinese =
        "校準會依序顯示五個目標點：左上、右上、右下、左下，最後是螢幕中央。\n\n" +
        "請坐穩並保持頭部不動，只用眼睛跟隨目標點。注視目標點，並在持續注視的同時用滑鼠點擊它（或按空白鍵）。請讓追蹤器能清楚看見您的臉。\n\n" +
        "準備好後，請選擇「開始校準」。若暫時不想校準，選擇「稍後再說」即可繼續閱讀。";

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }
        Instance = this;
        ResolveSceneUIReferences();
        BindSceneUI();
        RefreshSceneUI();
    }
    private void Update()
    {
        if (reader == null) reader = FindFirstObjectByType<AIReadingController>();
        GameObject panel = reader != null ? reader.ActiveReaderPanel : null;
        bool readerActive = panel != null && panel.activeInHierarchy;
        if (readerActive && !hasDecision)
        {
            consentOpen = true;
            tutorialOpen = false;
        }
        else if (!readerActive && readerWasActive)
        {
            ResetForBookExit();
        }
        readerWasActive = readerActive;
        UpdateCalibrationGate();
        SetReaderInputBlocked(consentOpen || tutorialOpen);
        RefreshEyeTrackingButtonLabels();
        RefreshSceneUI();
    }

    private void UpdateCalibrationGate()
    {
        if (!consentGranted || !TrackingEnabled) return;
        GazeCalibration calibration = GazeCalibration.Instance;
        GazeDwellManager dwell = GazeDwellManager.Instance;
        if (calibration != null && calibration.IsRunning)
        {
            if (!calibrationPending)
            {
                calibrationPending = true;
                if (dwell != null) dwell.DisableGaze();
            }
            return;
        }
        if (calibrationPending)
        {
            calibrationPending = false;
            if (calibration != null && !calibration.HasFailed && dwell != null) dwell.EnableGaze();
        }
    }

    public void BeginBookSession()
    {
        ResetBookSession(true);
    }

    public void ResetForBookExit()
    {
        ResetBookSession(false);
    }

    private void ResetBookSession(bool bookIsOpening)
    {
        hasDecision = false;
        consentGranted = false;
        tutorialOpen = false;
        calibrationPending = false;
        RestoreReaderInput();
        StopGaze();
        StopNonTrackingMusic();
        if (StoryAudioManager.Instance != null) StoryAudioManager.Instance.StopAll();
        GazeCalibration calibration = GazeCalibration.Instance;
        if (calibration != null) calibration.ResetSession();
        if (reader == null) reader = FindFirstObjectByType<AIReadingController>();
        storyPanel = reader != null ? reader.ActiveReaderPanel : null;
        readerWasActive = bookIsOpening && storyPanel != null && storyPanel.activeInHierarchy;
        consentOpen = bookIsOpening && readerWasActive;
        SetReaderInputBlocked(consentOpen);
        RefreshSceneUI();
    }

    public void ToggleEyeTracking()
    {
        if (TrackingEnabled)
        {
            consentGranted = false;
            hasDecision = true;
            consentOpen = false;
            tutorialOpen = false;
            RestoreReaderInput();
            StopGaze();
            StartNonTrackingMusic();
        }
        else
        {
            tutorialOpen = false;
            consentOpen = true;
        }
    }

    public void ToggleLanguage()
    {
        useChineseLanguage = !useChineseLanguage;
        RefreshSceneUI();
    }
    private void AgreeAndCalibrate()
    {
        consentGranted = true;
        hasDecision = true;
        consentOpen = false;
        tutorialOpen = true;
        ShowStoryPanel();
        StopNonTrackingMusic();
    }

    private void DeclineAndContinue()
    {
        consentGranted = false;
        hasDecision = true;
        consentOpen = false;
        tutorialOpen = false;
        RestoreReaderInput();
        StopGaze();
        StartNonTrackingMusic();
        ShowStoryPanel();
    }

    private void ShowStoryPanel()
    {
        if (reader == null) reader = FindFirstObjectByType<AIReadingController>();
        if (reader != null) storyPanel = reader.ActiveReaderPanel;
        if (storyPanel != null) storyPanel.SetActive(true);
    }

    private void BeginCalibration()
    {
        tutorialOpen = false;
        RestoreReaderInput();
        StartGaze();
        GazeDwellManager dwell = GazeDwellManager.Instance;
        if (dwell == null) dwell = FindFirstObjectByType<GazeDwellManager>();
        if (dwell != null) dwell.DisableGaze();
        GazeCalibration calibration = GazeCalibration.Instance;
        if (calibration != null) calibration.StartCalibration();
        else Debug.LogError("[Reader Consent] GazeCalibration was not found.");
        calibrationPending = calibration != null;
    }

    private void SkipCalibration()
    {
        tutorialOpen = false;
        consentGranted = false;
        RestoreReaderInput();
        StopGaze();
        StartNonTrackingMusic();
    }

    private void StartGaze()
    {
        if (TrackingEnabled) return;

        BeamGazeProvider provider = BeamGazeProvider.Instance;
        if (provider == null)
        {
            Debug.LogError("[Reader Consent] BeamGazeProvider was not found. Story reading remains available.");
            return;
        }

        provider.StartTracking();

        TrackingEnabled = true;
        Debug.Log("[Reader Consent] Eye tracking enabled after consent.");
    }

    private void StartNonTrackingMusic()
    {
        NonEyeTrackingMusicPlaylist playlist = GetComponent<NonEyeTrackingMusicPlaylist>();
        if (playlist == null) playlist = FindFirstObjectByType<NonEyeTrackingMusicPlaylist>();
        if (playlist != null)
        {
            if (reader == null) reader = FindFirstObjectByType<AIReadingController>();
            string bookPath = reader != null ? reader.jsonResourcePath : string.Empty;
            playlist.StartPlaylistForBook(bookPath);
        }
    }

    private void StopNonTrackingMusic()
    {
        NonEyeTrackingMusicPlaylist playlist = GetComponent<NonEyeTrackingMusicPlaylist>();
        if (playlist == null) playlist = FindFirstObjectByType<NonEyeTrackingMusicPlaylist>();
        if (playlist != null) playlist.StopPlaylist();
    }

    private void StopGaze()
    {
        GazeDwellManager dwell = GazeDwellManager.Instance;
        if (dwell == null) dwell = FindFirstObjectByType<GazeDwellManager>();
        if (dwell != null) dwell.DisableGaze();

        if (BeamGazeProvider.Instance != null) BeamGazeProvider.Instance.StopTracking();
        TrackingEnabled = false;
        Debug.Log("[Reader Consent] Eye tracking disabled.");
    }

    private void SetReaderInputBlocked(bool blocked)
    {
        if (blocked)
        {
            if (blockedReaderGroup == null)
            {
                GameObject panel = reader != null ? reader.ActiveReaderPanel : null;
                if (panel == null) return;
                blockedReaderGroup = panel.GetComponent<CanvasGroup>();
                if (blockedReaderGroup == null) blockedReaderGroup = panel.AddComponent<CanvasGroup>();
                readerGroupWasInteractable = blockedReaderGroup.interactable;
                readerGroupBlockedRaycasts = blockedReaderGroup.blocksRaycasts;
            }

            blockedReaderGroup.interactable = false;
            blockedReaderGroup.blocksRaycasts = false;
            return;
        }

        RestoreReaderInput();
    }

    private void RestoreReaderInput()
    {
        if (blockedReaderGroup != null)
        {
            blockedReaderGroup.interactable = readerGroupWasInteractable;
            blockedReaderGroup.blocksRaycasts = readerGroupBlockedRaycasts;
            blockedReaderGroup = null;
        }
    }

    private void RefreshEyeTrackingButtonLabels()
    {
        string text = TrackingEnabled ? "Eye Tracking: ON" : "Eye Tracking: OFF";
        foreach (var button in FindObjectsByType<UnityEngine.UI.Button>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (button.name != "EyeTrackingToggleButton") continue;
            var tmp = button.GetComponentInChildren<TMPro.TMP_Text>(true);
            if (tmp != null) tmp.text = text;
            var legacy = button.GetComponentInChildren<UnityEngine.UI.Text>(true);
            if (legacy != null) legacy.text = text;
        }
    }

    private void ResolveSceneUIReferences()
    {
        if (consentPanel != null)
        {
            Transform uiRoot = consentPanel.transform.parent;
            if (consentPanelChinese == null && uiRoot != null)
            {
                Transform chinese = uiRoot.Find("ConsentPanel cn");
                if (chinese != null) consentPanelChinese = chinese.gameObject;
            }
            if (consentLanguageButton == null && uiRoot != null)
                consentLanguageButton = FindButton(uiRoot.gameObject, "LanguageButton");

            if (consentPanelChinese != null)
            {
                if (chineseAgreeButton == null) chineseAgreeButton = FindButton(consentPanelChinese, "AgreeButton");
                if (chineseDeclineButton == null) chineseDeclineButton = FindButton(consentPanelChinese, "DeclineButton");
            }

            if (consentTitleChinese == null && consentPanelChinese != null)
                consentTitleChinese = FindText(consentPanelChinese, "Title");
            if (consentBodyChinese == null && consentPanelChinese != null)
                consentBodyChinese = FindText(consentPanelChinese, "Body");
        }

        if (tutorialPanel == null) return;
        if (englishTutorialCard == null)
        {
            Transform english = tutorialPanel.transform.Find("TutorialCard");
            if (english != null) englishTutorialCard = english.gameObject;
        }
        if (chineseTutorialCard == null)
        {
            Transform chinese = tutorialPanel.transform.Find("TutorialCard Chinese");
            if (chinese != null) chineseTutorialCard = chinese.gameObject;
        }
        if (chineseBeginCalibrationButton == null)
            chineseBeginCalibrationButton = FindButton(chineseTutorialCard, "BeginCalibrationButton");
        if (chineseSkipCalibrationButton == null)
            chineseSkipCalibrationButton = FindButton(chineseTutorialCard, "SkipCalibrationButton");
    }

    private static Button FindButton(GameObject root, string objectName)
    {
        if (root == null) return null;
        foreach (Button button in root.GetComponentsInChildren<Button>(true))
            if (button != null && button.name == objectName) return button;
        return null;
    }

    private void BindSceneUI()
    {
        AddButton(agreeButton, AgreeAndCalibrate);
        AddButton(declineButton, DeclineAndContinue);
        AddButton(chineseAgreeButton, AgreeAndCalibrate);
        AddButton(chineseDeclineButton, DeclineAndContinue);
        AddButton(consentLanguageButton, ToggleLanguage);
        AddButton(tutorialLanguageButton, ToggleLanguage);
        AddButton(beginCalibrationButton, BeginCalibration);
        AddButton(skipCalibrationButton, SkipCalibration);
        AddButton(chineseBeginCalibrationButton, BeginCalibration);
        AddButton(chineseSkipCalibrationButton, SkipCalibration);
    }

    private static void AddButton(Button button, UnityEngine.Events.UnityAction action)
    {
        if (button == null) return;
        button.onClick.RemoveListener(action);
        button.onClick.AddListener(action);
    }

    private static TMPro.TMP_Text FindText(GameObject root, string objectName)
    {
        if (root == null) return null;
        foreach (TMPro.TMP_Text text in root.GetComponentsInChildren<TMPro.TMP_Text>(true))
            if (text != null && text.name == objectName) return text;
        return null;
    }

    private void RefreshSceneUI()
    {
        if (consentPanel != null) consentPanel.SetActive(consentOpen && !useChineseLanguage);
        if (consentPanelChinese != null) consentPanelChinese.SetActive(consentOpen && useChineseLanguage);
        if (tutorialPanel != null) tutorialPanel.SetActive(tutorialOpen);
        // These runtime panels are authored in the scene and hidden through
        // SetActive. Keep the actual card children enabled when their parent
        // panel is shown; otherwise the user sees an empty overlay.
        if (consentPanel != null)
        {
            Transform card = consentPanel.transform.Find("ConsentCard");
            if (card != null) card.gameObject.SetActive(true);
        }
        if (consentPanelChinese != null)
        {
            Transform card = consentPanelChinese.transform.Find("ConsentCard");
            if (card != null) card.gameObject.SetActive(true);
        }
        if (englishTutorialCard != null)
            englishTutorialCard.SetActive(tutorialOpen && !useChineseLanguage);
        if (chineseTutorialCard != null)
            chineseTutorialCard.SetActive(tutorialOpen && useChineseLanguage);
        if (consentLanguageButton != null)
        {
            GameObject languageObject = consentLanguageButton.gameObject;
            languageObject.SetActive(consentOpen);
            if (consentOpen && languageObject.transform.parent == consentPanel.transform.parent &&
                languageObject.transform.GetSiblingIndex() != languageObject.transform.parent.childCount - 1)
                languageObject.transform.SetAsLastSibling();
        }
        if (tutorialLanguageButton != null)
        {
            GameObject languageObject = tutorialLanguageButton.gameObject;
            languageObject.SetActive(tutorialOpen);
            if (tutorialOpen && languageObject.transform.parent == tutorialPanel.transform &&
                languageObject.transform.GetSiblingIndex() != languageObject.transform.parent.childCount - 1)
                languageObject.transform.SetAsLastSibling();
        }
    }    private static void SetText(TMP_Text text, string value)
    { if (text != null && text.text != value) text.text = value; }
    private static void SetButtonLabel(Button button, string value)
    { if (button != null) SetText(button.GetComponentInChildren<TMP_Text>(true), value); }

    private static void RemoveButton(Button button, UnityEngine.Events.UnityAction action)
    { if (button != null) button.onClick.RemoveListener(action); }

    private void OnDestroy()
    {
        RestoreReaderInput();
        RemoveButton(agreeButton, AgreeAndCalibrate);
        RemoveButton(declineButton, DeclineAndContinue);
        RemoveButton(chineseAgreeButton, AgreeAndCalibrate);
        RemoveButton(chineseDeclineButton, DeclineAndContinue);
        RemoveButton(beginCalibrationButton, BeginCalibration);
        RemoveButton(chineseBeginCalibrationButton, BeginCalibration);
        RemoveButton(skipCalibrationButton, SkipCalibration);
        RemoveButton(chineseSkipCalibrationButton, SkipCalibration);
        if (Instance == this) Instance = null;
    }
}

