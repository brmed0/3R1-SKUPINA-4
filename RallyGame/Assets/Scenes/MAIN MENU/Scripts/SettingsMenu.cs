using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Lives on the settings panel. Controls: master volume, music volume,
// resolution (< >), fullscreen. Values are saved with PlayerPrefs.
public class SettingsMenu : MonoBehaviour
{
    [Header("Audio")]
    [SerializeField] Slider masterSlider;
    [SerializeField] Slider musicSlider;
    [SerializeField] TMP_Text masterValueText;
    [SerializeField] TMP_Text musicValueText;

    [Header("Video")]
    [SerializeField] TMP_Text resolutionText;
    [SerializeField] Toggle fullscreenToggle;
    [SerializeField] TMP_Text fullscreenText;

    [Header("Optional")]
    [SerializeField] AudioSource musicSource;   // drag your music AudioSource here when you have one

    public const string MasterKey = "MasterVolume";
    public const string MusicKey = "MusicVolume";
    const string FullscreenKey = "Fullscreen";
    const string WidthKey = "ResWidth";
    const string HeightKey = "ResHeight";
    const float DefaultVolume = 0.8f;

    readonly List<Vector2Int> resolutions = new List<Vector2Int>();
    int resIndex;

    // Other scripts can read this, e.g. audioSource.volume = SettingsMenu.MusicVolume;
    public static float MusicVolume => PlayerPrefs.GetFloat(MusicKey, DefaultVolume);

    // Applies the saved settings every time the game starts, even before this panel is opened
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void ApplySavedSettings()
    {
        AudioListener.volume = PlayerPrefs.GetFloat(MasterKey, DefaultVolume);
        if (PlayerPrefs.HasKey(WidthKey) && PlayerPrefs.HasKey(HeightKey))
        {
            bool fs = PlayerPrefs.GetInt(FullscreenKey, 1) == 1;
            Screen.SetResolution(PlayerPrefs.GetInt(WidthKey), PlayerPrefs.GetInt(HeightKey),
                fs ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed);
        }
    }

    void Awake()
    {
        BuildResolutionList();
        masterSlider.onValueChanged.AddListener(v => { AudioListener.volume = v; UpdateTexts(); });
        musicSlider.onValueChanged.AddListener(v => { ApplyMusic(v); UpdateTexts(); });
        fullscreenToggle.onValueChanged.AddListener(_ => UpdateTexts());
    }

    // Opening the panel shows the last saved values (unsaved changes are dropped)
    void OnEnable() => Load();
    public void CancelChanges() => Load();

    void BuildResolutionList()
    {
        resolutions.Clear();
        foreach (var r in Screen.resolutions)
        {
            var v = new Vector2Int(r.width, r.height);
            if (!resolutions.Contains(v)) resolutions.Add(v);
        }
        if (resolutions.Count == 0) resolutions.Add(new Vector2Int(Screen.width, Screen.height));
        resolutions.Sort((a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y));
    }

    int FindClosest(int w, int h)
    {
        int best = 0, bestDist = int.MaxValue;
        for (int i = 0; i < resolutions.Count; i++)
        {
            int d = Mathf.Abs(resolutions[i].x - w) + Mathf.Abs(resolutions[i].y - h);
            if (d < bestDist) { bestDist = d; best = i; }
        }
        return best;
    }

    void Load()
    {
        masterSlider.SetValueWithoutNotify(PlayerPrefs.GetFloat(MasterKey, DefaultVolume));
        musicSlider.SetValueWithoutNotify(PlayerPrefs.GetFloat(MusicKey, DefaultVolume));
        fullscreenToggle.SetIsOnWithoutNotify(PlayerPrefs.GetInt(FullscreenKey, Screen.fullScreen ? 1 : 0) == 1);
        resIndex = FindClosest(PlayerPrefs.GetInt(WidthKey, Screen.width), PlayerPrefs.GetInt(HeightKey, Screen.height));
        AudioListener.volume = masterSlider.value;
        ApplyMusic(musicSlider.value);
        UpdateTexts();
    }

    void ApplyMusic(float v)
    {
        if (musicSource != null) musicSource.volume = v;
    }

    void UpdateTexts()
    {
        masterValueText.text = Mathf.RoundToInt(masterSlider.value * 100f).ToString();
        musicValueText.text = Mathf.RoundToInt(musicSlider.value * 100f).ToString();
        var r = resolutions[resIndex];
        resolutionText.text = r.x + " x " + r.y;
        fullscreenText.text = fullscreenToggle.isOn ? "ON" : "OFF";
    }

    // < button
    public void PreviousResolution()
    {
        resIndex = (resIndex - 1 + resolutions.Count) % resolutions.Count;
        UpdateTexts();
    }

    // > button
    public void NextResolution()
    {
        resIndex = (resIndex + 1) % resolutions.Count;
        UpdateTexts();
    }

    // DEFAULT button
    public void ResetToDefault()
    {
        masterSlider.value = DefaultVolume;
        musicSlider.value = DefaultVolume;
        fullscreenToggle.isOn = true;
        resIndex = FindClosest(Screen.currentResolution.width, Screen.currentResolution.height);
        UpdateTexts();
    }

    // SAVE button (the button also closes the panel)
    public void Save()
    {
        var r = resolutions[resIndex];
        PlayerPrefs.SetFloat(MasterKey, masterSlider.value);
        PlayerPrefs.SetFloat(MusicKey, musicSlider.value);
        PlayerPrefs.SetInt(FullscreenKey, fullscreenToggle.isOn ? 1 : 0);
        PlayerPrefs.SetInt(WidthKey, r.x);
        PlayerPrefs.SetInt(HeightKey, r.y);
        PlayerPrefs.Save();
        Screen.SetResolution(r.x, r.y, fullscreenToggle.isOn ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed);
    }
}
