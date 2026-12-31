using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;

// Lives on the settings panel. Controls: master volume, music volume,
// graphics quality, resolution, fullscreen. Values are saved with PlayerPrefs.
public class SettingsMenu : MonoBehaviour
{
    [Header("Audio")]
    [SerializeField] Slider masterSlider;
    [SerializeField] Slider musicSlider;
    [SerializeField] TMP_Text masterValueText;
    [SerializeField] TMP_Text musicValueText;

    [Header("Video")]
    [SerializeField] Slider distanceSlider;
    [SerializeField] TMP_Text distanceText;
    [SerializeField] Slider qualitySlider;
    [SerializeField] TMP_Text qualityText;
    [SerializeField] TMP_Text resolutionText;
    [SerializeField] Toggle fullscreenToggle;
    [SerializeField] TMP_Text fullscreenText;
    [SerializeField] Toggle softBodyToggle;
    [SerializeField] TMP_Text softBodyText;

    [Header("Optional")]
    [SerializeField] AudioSource musicSource;   // drag your music AudioSource here when you have one

    public const string MasterKey = "MasterVolume";
    public const string MusicKey = "MusicVolume";
    const string FullscreenKey = "Fullscreen";
    const string SoftBodyKey = "SoftBodyPhysics";
    public static bool SoftBodyEnabled => PlayerPrefs.GetInt(SoftBodyKey, 0) == 1;

    public static void SetSoftBody(bool enabled)
    {
        if (enabled == SoftBodyEnabled) return;
        PlayerPrefs.SetInt(SoftBodyKey, enabled ? 1 : 0);
        if (!enabled)
            foreach (var car in FindObjectsByType<G36Visuals>(FindObjectsInactive.Include))
                car.RepairPanels();
    }

    const string WidthKey = "ResWidth";
    const string HeightKey = "ResHeight";
    const string DistanceKey = "TextureDistanceIndex";
    const string QualityKey = "TextureQualityIndex";
    const int DefaultDistance = 2;
    const int DefaultQuality = 2;
    // A one-level bias halves/doubles the distance at which a mip becomes visible.
    static readonly float[] DistanceBias = { 1f, .5f, 0f, -.5f, -1f };
    static readonly string[] Qualities = { "Low", "Medium", "High" };
    public static int MaxDistanceIndex => DistanceBias.Length - 1;
    public static int MaxQualityIndex => Qualities.Length - 1;
    public static int DistanceIndex => Mathf.Clamp(PlayerPrefs.GetInt(DistanceKey, DefaultDistance), 0, MaxDistanceIndex);
    public static int QualityIndex => Mathf.Clamp(PlayerPrefs.GetInt(QualityKey, DefaultQuality), 0, MaxQualityIndex);
    public static string DistanceLabel(int index) => Mathf.RoundToInt(100f * Mathf.Pow(2, -DistanceBias[index])) + "%";
    public static string QualityLabel(int index) => Qualities[index];

    public static void SetGraphics(int distance, int quality)
    {
        distance = Mathf.Clamp(distance, 0, MaxDistanceIndex);
        quality = Mathf.Clamp(quality, 0, MaxQualityIndex);
        bool qualityChanged = QualityIndex != quality;
        bool changed = DistanceIndex != distance || qualityChanged;
        PlayerPrefs.SetInt(DistanceKey, distance);
        PlayerPrefs.SetInt(QualityKey, quality);
        if (qualityChanged) ApplyQuality();
        if (changed) ApplyDistance();
    }

    static void ApplyQuality()
    {
        RallyGraphics.Apply(QualityIndex);
        int limit = MaxQualityIndex - QualityIndex;
        if (QualitySettings.globalTextureMipmapLimit != limit)
            QualitySettings.globalTextureMipmapLimit = limit;
    }

    static readonly Dictionary<Texture2D, float> originalBias = new Dictionary<Texture2D, float>();

    static void RestoreDistance()
    {
        foreach (var pair in originalBias)
            if (pair.Key) pair.Key.mipMapBias = pair.Value;
        originalBias.Clear();
    }

    static void ApplyDistance()
    {
        RestoreDistance();
        float offset = DistanceBias[DistanceIndex];
        if (offset == 0) return;
        // Keep authored offsets and skip non-mipmapped textures and temporary assets.
        foreach (var texture in Resources.FindObjectsOfTypeAll<Texture2D>())
        {
            if (texture.mipmapCount <= 1 || (texture.hideFlags & HideFlags.DontSaveInBuild) != 0) continue;
            originalBias[texture] = texture.mipMapBias;
            texture.mipMapBias += offset;
        }
    }

    static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => ApplyDistance();
    static void OnSceneUnloaded(Scene scene)
    {
        // Release references before Unity unloads unused assets during a stage change.
        RestoreDistance();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void InitializeTextures()
    {
        ApplyQuality();
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        SceneManager.sceneUnloaded -= OnSceneUnloaded;
        SceneManager.sceneUnloaded += OnSceneUnloaded;
#if UNITY_EDITOR
        UnityEditor.AssemblyReloadEvents.beforeAssemblyReload -= RestoreDistance;
        UnityEditor.AssemblyReloadEvents.beforeAssemblyReload += RestoreDistance;
#endif
        Application.quitting -= RestoreDistance;
        Application.quitting += RestoreDistance;
    }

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
        distanceSlider.maxValue = MaxDistanceIndex;
        qualitySlider.maxValue = MaxQualityIndex;
        qualitySlider.onValueChanged.AddListener(_ => UpdateTexts());
        distanceSlider.onValueChanged.AddListener(_ => UpdateTexts());
        masterSlider.onValueChanged.AddListener(v => { AudioListener.volume = v; UpdateTexts(); });
        musicSlider.onValueChanged.AddListener(v => { ApplyMusic(v); UpdateTexts(); });
        fullscreenToggle.onValueChanged.AddListener(_ => UpdateTexts());
        softBodyToggle.onValueChanged.AddListener(_ => UpdateTexts());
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
        distanceSlider.SetValueWithoutNotify(DistanceIndex);
        qualitySlider.SetValueWithoutNotify(QualityIndex);
        masterSlider.SetValueWithoutNotify(PlayerPrefs.GetFloat(MasterKey, DefaultVolume));
        musicSlider.SetValueWithoutNotify(PlayerPrefs.GetFloat(MusicKey, DefaultVolume));
        softBodyToggle.SetIsOnWithoutNotify(SoftBodyEnabled);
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
        distanceText.text = DistanceLabel(Mathf.RoundToInt(distanceSlider.value));
        qualityText.text = QualityLabel(Mathf.RoundToInt(qualitySlider.value));
        masterValueText.text = Mathf.RoundToInt(masterSlider.value * 100f).ToString();
        musicValueText.text = Mathf.RoundToInt(musicSlider.value * 100f).ToString();
        var r = resolutions[resIndex];
        resolutionText.text = r.x + " x " + r.y;
        fullscreenText.text = fullscreenToggle.isOn ? "ON" : "OFF";
        softBodyText.text = softBodyToggle.isOn ? "ON" : "OFF";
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
        distanceSlider.value = DefaultDistance;
        qualitySlider.value = DefaultQuality;
        masterSlider.value = DefaultVolume;
        musicSlider.value = DefaultVolume;
        fullscreenToggle.isOn = true;
        softBodyToggle.isOn = false;
        resIndex = FindClosest(Screen.currentResolution.width, Screen.currentResolution.height);
        UpdateTexts();
    }

    // SAVE button (the button also closes the panel)
    public void Save()
    {
        var r = resolutions[resIndex];
        SetGraphics(Mathf.RoundToInt(distanceSlider.value), Mathf.RoundToInt(qualitySlider.value));
        PlayerPrefs.SetFloat(MasterKey, masterSlider.value);
        PlayerPrefs.SetFloat(MusicKey, musicSlider.value);
        SetSoftBody(softBodyToggle.isOn);
        PlayerPrefs.SetInt(FullscreenKey, fullscreenToggle.isOn ? 1 : 0);
        PlayerPrefs.SetInt(WidthKey, r.x);
        PlayerPrefs.SetInt(HeightKey, r.y);
        PlayerPrefs.Save();
        Screen.SetResolution(r.x, r.y, fullscreenToggle.isOn ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed);
    }
}
