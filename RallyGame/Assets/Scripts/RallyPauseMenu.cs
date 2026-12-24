using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Listen to the existing HUD button, keeping its entire hit area hidden during pause.
[RequireComponent(typeof(SketchButton))]
[DefaultExecutionOrder(-100)]
public sealed class RallyPauseMenu : MonoBehaviour
{
    [SerializeField] TMP_FontAsset headingFont;
    [SerializeField] TMP_FontAsset labelFont;
    [SerializeField] PineRidgeStageClock stage;
    [SerializeField] ToolbarController toolbar;

    static readonly string[] Actions = { "Continue", "Settings", "Retry", "Main Menu", "Rage Quit" };
    static readonly Color Inactive = new Color32(213, 220, 231, 255);
    const float Step = 104f;
    const float Duration = .15f;

    SketchButton toggle;
    CanvasGroup overlay, icon;
    readonly TextMeshProUGUI[] values = new TextMeshProUGUI[5];
    Slider distanceSlider, qualitySlider;
    RawImage backdrop;
    RectTransform panel, marker, track;
    TextMeshProUGUI title;
    readonly TextMeshProUGUI[] labels = new TextMeshProUGUI[6];
    readonly float[] emphasis = new float[6];
    int selected;
    float markerFrom, slideTime, fade;
    bool paused, settings, oldAudio, oldVisible, oldNavigation;
    float oldScale;
    CursorLockMode oldLock;
    EventSystem events;
    RenderTexture snapshot;
    Material pauseBlur;
    Coroutine capture;
    int captureStarted;
    Canvas hud;

    void OnEnable()
    {
        // Runtime UI listeners don't survive a Unity script reload. Rebuild them
        // before resuming the stage so the driver never loses control of the menu.
        bool rebuilding = overlay && labels[0] == null;
        if (rebuilding) Destroy(overlay.gameObject);
        toggle = GetComponent<SketchButton>();
        hud = GetComponentInParent<Canvas>();
        if (!TryGetComponent(out icon)) icon = gameObject.AddComponent<CanvasGroup>();
        if (rebuilding || !overlay) BuildOverlay();
        toggle.onClick.AddListener(OpenPause);
#if UNITY_EDITOR
        if (rebuilding) OpenPause();
#endif
    }

    void OnDisable()
    {
        toggle.onClick.RemoveListener(OpenPause);
        if (paused) RestoreGame();
        ReleaseFrame();
        if (overlay) overlay.gameObject.SetActive(false);
        fade = 0;
    }

    void OnDestroy()
    {
        if (pauseBlur) Destroy(pauseBlur);
        if (overlay) Destroy(overlay.gameObject);
    }

    int heldDirection;
    float nextScroll;

    int ReadMenuStep(Gamepad pad)
    {
        float y = pad?.leftStick.ReadValue().y ?? 0f;
        int direction = 0;
        if (pad != null)
        {
            if (pad.dpad.up.isPressed || pad.dpad.up.wasPressedThisFrame) direction = -1;
            else if (pad.dpad.down.isPressed || pad.dpad.down.wasPressedThisFrame) direction = 1;
            else if (y > (heldDirection == -1 ? .35f : .55f)) direction = -1;
            else if (y < (heldDirection == 1 ? -.35f : -.55f)) direction = 1;
        }
        bool changed = direction != heldDirection;
        heldDirection = direction;
        if (direction == 0 || (!changed && Time.unscaledTime < nextScroll)) return 0;
        nextScroll = Time.unscaledTime + (changed ? .4f : .12f);
        return direction;
    }

    void Update()
    {
        var key = Keyboard.current;
        var pad = Gamepad.current;
        if (key?.escapeKey.wasPressedThisFrame == true || pad?.startButton.wasPressedThisFrame == true
            || (paused && pad?.buttonEast.wasPressedThisFrame == true))
        {
            if (settings) ShowPage(false);
            else if (paused) RestoreGame();
            else OpenPause();
            return;
        }
        if (!paused) return;
        int count = settings ? values.Length + 1 : Actions.Length;
        int step = ReadMenuStep(pad);
        if (key?.upArrowKey.wasPressedThisFrame == true) step = -1;
        if (key?.downArrowKey.wasPressedThisFrame == true) step = 1;
        if (step != 0) Select((selected + count + step) % count);
        if (settings && selected < values.Length)
        {
            if (key?.leftArrowKey.wasPressedThisFrame == true || pad?.dpad.left.wasPressedThisFrame == true) Adjust(-1);
            if (key?.rightArrowKey.wasPressedThisFrame == true || pad?.dpad.right.wasPressedThisFrame == true) Adjust(1);
        }
        bool confirm = pad?.buttonSouth.wasPressedThisFrame == true;
        if (confirm && !settings && (selected == 0 || selected == 2))
            FindFirstObjectByType<WhellContoll>()?.SuppressMenuConfirm();
        if (confirm || key?.enterKey.wasPressedThisFrame == true || key?.numpadEnterKey.wasPressedThisFrame == true)
            Activate(selected);
    }

    void OpenPause()
    {
        if (paused) return;
        if (toolbar) toolbar.ClosePopup();
        FollowCamera.ExitFreeCamera();
        oldScale = Time.timeScale;
        oldAudio = AudioListener.pause;
        oldLock = Cursor.lockState;
        oldVisible = Cursor.visible;
        events = EventSystem.current;
        if (events)
        {
            oldNavigation = events.sendNavigationEvents;
            events.sendNavigationEvents = false;
            events.SetSelectedGameObject(null);
        }
        paused = true;
        Time.timeScale = 0;
        AudioListener.pause = true;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        ReleaseFrame();
        ShowPage(false);
        overlay.transform.SetAsLastSibling();
        icon.alpha = 0;
        icon.blocksRaycasts = icon.interactable = false;
        overlay.gameObject.SetActive(true);
        overlay.blocksRaycasts = true;
        overlay.alpha = fade = 0;
        // The Game view may be hidden or have no frame available to blur.
        // Leave the menu legible even if the capture never completes.
        backdrop.color = new Color(.028f, .039f, .055f, .48f);
        captureStarted = Time.frameCount;
        capture = StartCoroutine(CaptureFrame());
    }

    void RestoreGame()
    {
        paused = settings = false;
        if (toggle.IsX) toggle.SetX(false, false);
        if (icon)
        {
            icon.alpha = 1;
            icon.blocksRaycasts = icon.interactable = true;
        }
        Time.timeScale = oldScale;
        AudioListener.pause = oldAudio;
        Cursor.lockState = oldLock;
        Cursor.visible = oldVisible;
        if (events)
        {
            events.sendNavigationEvents = oldNavigation;
            events.SetSelectedGameObject(null);
        }
        if (capture != null)
        {
            StopCoroutine(capture);
            if (hud) hud.enabled = true;
        }
        capture = null;
        if (overlay) overlay.blocksRaycasts = false;
    }

    void ReleaseFrame()
    {
        if (backdrop) backdrop.texture = null;
        if (snapshot) RenderTexture.ReleaseTemporary(snapshot);
        snapshot = null;
    }

    static RenderTexture GetFrame(int width, int height)
    {
        var texture = RenderTexture.GetTemporary(width, height);
        texture.filterMode = FilterMode.Bilinear;
        texture.wrapMode = TextureWrapMode.Clamp;
        return texture;
    }

    // Blur once when pausing. Both menu pages share the finished frame.
    IEnumerator CaptureFrame()
    {
        // Capture gameplay without the HUD.
        hud.enabled = false;
        yield return new WaitForEndOfFrame();
        hud.enabled = true;
        int w = Screen.width, h = Screen.height;
        var previous = RenderTexture.active;
        var frame = GetFrame(w, h);
        try
        {
            ScreenCapture.CaptureScreenshotIntoRenderTexture(frame);
            // Keep the blur radius consistent across screen resolutions.
            const int blurHeight = 320;
            while (h > blurHeight)
            {
                h = Mathf.Max(blurHeight, h / 2);
                w = Mathf.Max(1, Mathf.RoundToInt(h * (float)Screen.width / Screen.height));
                var smaller = GetFrame(w, h);
                Graphics.Blit(frame, smaller);
                RenderTexture.ReleaseTemporary(frame);
                frame = smaller;
            }

            if (!pauseBlur)
                pauseBlur = new Material(Resources.Load<Shader>("RallyPauseBlur"));
            var horizontal = GetFrame(w, h);
            try
            {
                pauseBlur.SetVector("_Direction", new Vector4(1, 0, 0, 0));
                Graphics.Blit(frame, horizontal, pauseBlur);
                pauseBlur.SetVector("_Direction", new Vector4(0, 1, 0, 0));
                Graphics.Blit(horizontal, frame, pauseBlur);
            }
            finally
            {
                RenderTexture.ReleaseTemporary(horizontal);
            }
            backdrop.texture = snapshot = frame;
            backdrop.color = new Color(.82f, .84f, .88f, 1);
        }
        finally
        {
            RenderTexture.active = previous;
            if (frame != snapshot) RenderTexture.ReleaseTemporary(frame);
            capture = null;
        }
    }

    void ShowPage(bool showSettings)
    {
        settings = showSettings;
        // Settings fills the canvas. Pause keeps its left-hand sidebar.
        panel.anchorMax = settings ? Vector2.one : Vector2.up;
        panel.sizeDelta = settings ? Vector2.zero : new Vector2(687, 0);
        panel.anchoredPosition = Vector2.zero;
        title.text = settings ? "SETTINGS" : "PAUSE";
        int count = settings ? values.Length + 1 : Actions.Length;
        track.sizeDelta = new Vector2(2, Step * (count - 1) + 87);
        for (int i = 0; i < labels.Length; i++)
        {
            var row = (RectTransform)labels[i].transform.parent;
            if (i < values.Length)
            {
                // Stretch the settings rows with equal margins on both sides.
                row.anchorMax = settings ? Vector2.one : Vector2.up;
                row.sizeDelta = new Vector2(settings ? -180 : 570, Step);
                values[i].transform.parent.gameObject.SetActive(settings);
            }
            row.gameObject.SetActive(i < count);
            labels[i].text = i < Actions.Length ? Actions[i] : "Back";
        }
        if (settings) RefreshSettings();
        heldDirection = 0;
        selected = 0;
        slideTime = Duration;
        markerFrom = 0;
        for (int i = 0; i < labels.Length; i++) emphasis[i] = i == 0 ? 1 : 0;
        Animate(0);
    }

    void Select(int index)
    {
        if (!paused || index == selected) return;
        selected = index;
        markerFrom = marker.anchoredPosition.y;
        slideTime = 0;
    }

    void LateUpdate()
    {
        if (!overlay.gameObject.activeSelf) return;
        if (capture != null)
        {
            // WaitForEndOfFrame can stall when Unity stops painting the Game view.
            if (Time.frameCount - captureStarted < 2) return;
            StopCoroutine(capture);
            capture = null;
            if (hud) hud.enabled = true;
        }
        float dt = Time.unscaledDeltaTime;
        fade = Mathf.MoveTowards(fade, paused ? 1 : 0, dt / Duration);
        overlay.alpha = fade;
        if (!settings) panel.anchoredPosition = new Vector2(-64 * (1 - fade) * (1 - fade), 0);
        Animate(dt);
        if (!paused && fade == 0)
        {
            overlay.gameObject.SetActive(false);
            ReleaseFrame();
        }
    }

    void Animate(float dt)
    {
        slideTime = Mathf.Min(Duration, slideTime + dt);
        marker.anchoredPosition = new Vector2(0, Mathf.SmoothStep(markerFrom, -selected * Step, slideTime / Duration));
        for (int i = 0; i < labels.Length; i++)
        {
            float t = emphasis[i] = Mathf.MoveTowards(emphasis[i], i == selected ? 1 : 0, dt / Duration);
            var label = labels[i];
            label.color = Color.Lerp(Inactive, Color.white, t);
            label.fontStyle = i == selected ? FontStyles.Bold : FontStyles.Normal;
            label.transform.localScale = Vector3.one * Mathf.SmoothStep(1, 1.28f, t);
        }
    }

    void Activate(int index)
    {
        if (!paused) return;
        Select(index);
        if (settings)
        {
            if (index == values.Length) ShowPage(false);
            else if (index == 4) Adjust(SettingsMenu.SoftBodyEnabled ? -1 : 1);
            else Adjust(1);
            return;
        }
        switch (index)
        {
            case 0: RestoreGame(); break;
            case 1: ShowPage(true); break;
            case 2:
                RestoreGame();
                if (stage && stage.isActiveAndEnabled) stage.RestartStage();
                else SceneManager.LoadScene(gameObject.scene.buildIndex);
                break;
            case 3:
                RestoreGame();
                SceneManager.LoadScene("mainmenu");
                break;
            case 4:
                RestoreGame();
#if UNITY_EDITOR
                UnityEditor.EditorApplication.isPlaying = false;
#else
                Application.Quit();
#endif
                break;
        }
    }

    void Adjust(int direction)
    {
        if (selected == 4)
        {
            SettingsMenu.SetSoftBody(direction > 0);
            PlayerPrefs.Save();
            RefreshSettings();
            return;
        }
        if (selected >= 2)
        {
            var slider = selected == 2 ? distanceSlider : qualitySlider;
            slider.value += direction;
            return;
        }
        string key = selected == 0 ? SettingsMenu.MasterKey : SettingsMenu.MusicKey;
        float value = selected == 0 ? AudioListener.volume : SettingsMenu.MusicVolume;
        int step = Mathf.Clamp(Mathf.RoundToInt(value * 10) + direction, 0, 10);
        PlayerPrefs.SetFloat(key, step / 10f);
        if (selected == 0) AudioListener.volume = step / 10f;
        PlayerPrefs.Save();
        RefreshSettings();
    }

    void RefreshSettings()
    {
        labels[0].text = "Master";
        labels[1].text = "Music";
        values[0].text = $"{Mathf.RoundToInt(AudioListener.volume * 100)}%";
        values[1].text = $"{Mathf.RoundToInt(SettingsMenu.MusicVolume * 100)}%";
        labels[2].text = "Texture Distance";
        labels[3].text = "Graphics Quality";
        distanceSlider.SetValueWithoutNotify(SettingsMenu.DistanceIndex);
        qualitySlider.SetValueWithoutNotify(SettingsMenu.QualityIndex);
        values[2].text = SettingsMenu.DistanceLabel(SettingsMenu.DistanceIndex);
        values[3].text = SettingsMenu.QualityLabel(SettingsMenu.QualityIndex);
        labels[4].text = "Soft Body Physics <size=70%>(Experimental)</size>";
        values[4].text = SettingsMenu.SoftBodyEnabled ? "ON" : "OFF";
        labels[5].text = "Back";
    }

    void BuildOverlay()
    {
        // The scene canvas scales to 1080 reference units in height.
        var root = Rect("Pause Menu", transform.parent, 0, 0, 0, 0);
        root.anchorMin = Vector2.zero;
        root.anchorMax = Vector2.one;
        root.offsetMin = root.offsetMax = Vector2.zero;
        overlay = root.gameObject.AddComponent<CanvasGroup>();
        backdrop = root.gameObject.AddComponent<RawImage>();
        if (SystemInfo.graphicsUVStartsAtTop) backdrop.uvRect = new UnityEngine.Rect(0, 1, 1, -1);
        backdrop.color = new Color(.82f, .84f, .88f, 1);
        panel = Rect("Panel", root, 0, 0, 687, 0);
        panel.anchorMin = Vector2.zero;
        panel.gameObject.AddComponent<Image>().color = new Color(0, 0, 0, .55f);
        title = Text(Rect("Title", panel, 108, 108, 550, 144), headingFont, 110);
        title.fontStyle = FontStyles.Italic;
        track = Rect("Track", panel, 72, 334, 2, 503);
        track.gameObject.AddComponent<Image>().color = new Color(.8f, .86f, .95f, .25f);
        marker = Rect("Selection", track, 0, 0, 7, 87);
        marker.anchorMin = marker.anchorMax = marker.pivot = new Vector2(.5f, 1);
        marker.gameObject.AddComponent<Image>().color = Color.white;
        for (int i = 0; i < labels.Length; i++)
        {
            int index = i;
            var row = Rect(i < Actions.Length ? Actions[i] : "Back", panel, 90, 325 + Step * i, 570, Step);
            var hit = row.gameObject.AddComponent<Image>();
            hit.color = Color.clear;
            var button = row.gameObject.AddComponent<Button>();
            button.transition = Selectable.Transition.None;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.onClick.AddListener(() => Activate(index));
            var enter = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
            enter.callback.AddListener(_ => Select(index));
            row.gameObject.AddComponent<EventTrigger>().triggers.Add(enter);
            labels[i] = Text(Rect("Label", row, 18, 0, 420, Step), labelFont, 43);
            if (i < values.Length)
            {
                var controls = Rect("Controls", row, 0, 0, 280, Step);
                controls.anchorMin = controls.anchorMax = controls.pivot = Vector2.one;
                values[i] = Text(Rect("Value", controls, 70, 0, 140, Step), labelFont, 38);
                values[i].alignment = TextAlignmentOptions.Midline;
                if (i >= 2) values[i].fontSize = 31;
                if (i == 2) distanceSlider = GraphicsSlider(controls, index, SettingsMenu.MaxDistanceIndex);
                if (i == 3) qualitySlider = GraphicsSlider(controls, index, SettingsMenu.MaxQualityIndex);
                AdjustButton(controls, index, -1);
                AdjustButton(controls, index, 1);
            }
        }
        overlay.gameObject.SetActive(false);
    }

    Slider GraphicsSlider(RectTransform controls, int index, int max)
    {
        var hit = Rect("Graphics slider", controls, -290, 22, 270, 60);
        hit.gameObject.AddComponent<Image>().color = Color.clear;
        Rect("Track", hit, 0, 27, 270, 6).gameObject.AddComponent<Image>().color = new Color(1, 1, 1, .3f);
        var fill = Rect("Fill", hit, 0, 0, 0, -54);
        fill.pivot = new Vector2(0, .5f);
        fill.gameObject.AddComponent<Image>();
        var handle = Rect("Handle", hit, 0, 0, 14, -26);
        handle.pivot = new Vector2(.5f, .5f);
        var graphic = handle.gameObject.AddComponent<Image>();
        // Consume clicks here so the parent row does not also increment the value.
        hit.gameObject.AddComponent<EventTrigger>();
        var slider = hit.gameObject.AddComponent<Slider>();
        slider.navigation = new Navigation { mode = Navigation.Mode.None };
        slider.targetGraphic = graphic;
        slider.wholeNumbers = true;
        slider.maxValue = max;
        slider.fillRect = fill;
        slider.handleRect = handle;
        slider.onValueChanged.AddListener(_ =>
        {
            if (!paused || !settings) return;
            Select(index);
            SettingsMenu.SetGraphics((int)distanceSlider.value, (int)qualitySlider.value);
            PlayerPrefs.Save();
            RefreshSettings();
        });
        return slider;
    }

    void AdjustButton(RectTransform parent, int index, int direction)
    {
        bool plus = direction > 0;
        var hit = Rect(plus ? "Increase" : "Decrease", parent, plus ? 210 : 0, 12, 70, 80);
        hit.gameObject.AddComponent<Image>().color = Color.clear;
        var glyph = Text(Rect("Glyph", hit, 0, 0, 70, 80), labelFont, 43);
        glyph.alignment = TextAlignmentOptions.Midline;
        glyph.text = plus ? "+" : "−";
        var button = hit.gameObject.AddComponent<Button>();
        button.targetGraphic = glyph;
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        button.onClick.AddListener(() =>
        {
            if (!paused || !settings) return;
            Select(index);
            Adjust(direction);
        });
    }

    static RectTransform Rect(string name, Transform parent, float x, float y, float w, float h)
    {
        var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.gameObject.layer = parent.gameObject.layer;
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.up;
        rect.sizeDelta = new Vector2(w, h);
        rect.anchoredPosition = new Vector2(x, -y);
        return rect;
    }

    static TextMeshProUGUI Text(RectTransform rect, TMP_FontAsset font, float size)
    {
        rect.pivot = new Vector2(0, .5f);
        rect.anchoredPosition += Vector2.down * (rect.sizeDelta.y / 2);
        var text = rect.gameObject.AddComponent<TextMeshProUGUI>();
        text.font = font;
        text.fontSize = size;
        text.alignment = TextAlignmentOptions.MidlineLeft;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.raycastTarget = false;
        return text;
    }
}
