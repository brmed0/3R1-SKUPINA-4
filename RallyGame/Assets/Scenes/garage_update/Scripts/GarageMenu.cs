using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Lives on the garage panel. Click a car card to see its details, press SELECT to choose it.
// To add a car: duplicate a card inside the CarList content, then add an entry to the "Cars" list.
public class GarageMenu : MonoBehaviour
{
    public enum Drivetrain { FWD, AWD, RWD }

    [Serializable]
    public class Car
    {
        public string carName = "CAR NAME";
        [TextArea(2, 4)] public string description = "Short description of the car.";
        public string[] bullets;
        public int horsepower = 300;
        public int weightKg = 1200;
        public Drivetrain drivetrain = Drivetrain.AWD;

        [Header("Card in the list")]
        public Button cardButton;
        public Image frame;
        public TMP_Text nameText;
        public TMP_Text tagText;
    }

    [Header("Cars")]
    [SerializeField] Car[] cars;

    [Header("Card frames")]
    [SerializeField] Sprite frameNormal;
    [SerializeField] Sprite frameSelected;

    [Header("Details panel")]
    [SerializeField] TMP_Text carNameText;
    [SerializeField] TMP_Text descriptionText;
    [SerializeField] TMP_Text bulletsText;
    [SerializeField] TMP_Text horsepowerText;
    [SerializeField] TMP_Text weightText;
    [SerializeField] RectTransform horsepowerFill;
    [SerializeField] RectTransform weightFill;
    [SerializeField] Image[] drivetrainPills;      // FWD, AWD, RWD (in that order)
    [SerializeField] Color pillOn = new Color(0.78f, 0.09f, 0.09f, 1f);
    [SerializeField] Color pillOff = new Color(0.055f, 0.055f, 0.067f, 1f);

    [SerializeField] float maxHorsepower = 600f;   // bar length at 100%
    [SerializeField] float maxWeightKg = 2000f;

    const string SelectedKey = "SelectedCar";
    const string SelectedNameKey = "SelectedCarName";
    int current;

    // Read these from your game scene to spawn the chosen car
    public static int SelectedCarIndex => PlayerPrefs.GetInt(SelectedKey, 0);
    public static string SelectedCarName => PlayerPrefs.GetString(SelectedNameKey, "");

    void Awake()
    {
        for (int i = 0; i < cars.Length; i++)
        {
            int index = i;
            var c = cars[i];
            if (c.nameText != null) c.nameText.text = c.carName;
            if (c.tagText != null) c.tagText.text = c.drivetrain.ToString();
            if (c.cardButton != null) c.cardButton.onClick.AddListener(() => SelectCar(index));
        }
    }

    void OnEnable()
    {
        if (cars == null || cars.Length == 0) return;
        SelectCar(Mathf.Clamp(SelectedCarIndex, 0, cars.Length - 1));
    }

    // Called by the card buttons
    public void SelectCar(int index)
    {
        if (cars == null || index < 0 || index >= cars.Length) return;
        current = index;
        var car = cars[index];

        for (int i = 0; i < cars.Length; i++)
            if (cars[i].frame != null) cars[i].frame.sprite = i == index ? frameSelected : frameNormal;

        carNameText.text = car.carName;
        descriptionText.text = car.description;
        bulletsText.text = BuildBullets(car.bullets);
        horsepowerText.text = car.horsepower + " HP";
        weightText.text = car.weightKg + " KG";
        SetBar(horsepowerFill, car.horsepower / maxHorsepower);
        SetBar(weightFill, car.weightKg / maxWeightKg);

        for (int i = 0; i < drivetrainPills.Length; i++)
            drivetrainPills[i].color = i == (int)car.drivetrain ? pillOn : pillOff;
    }

    static void SetBar(RectTransform fill, float fraction)
    {
        if (fill == null) return;
        fill.anchorMin = new Vector2(0f, 0f);
        fill.anchorMax = new Vector2(Mathf.Clamp01(fraction), 1f);
        fill.offsetMin = Vector2.zero;
        fill.offsetMax = Vector2.zero;
    }

    static string BuildBullets(string[] bullets)
    {
        if (bullets == null || bullets.Length == 0) return "";
        var sb = new System.Text.StringBuilder();
        foreach (var b in bullets) sb.Append("<color=#EB1E1E>-</color>  ").Append(b).Append('\n');
        return sb.ToString().TrimEnd('\n');
    }

    // SELECT button (the button also closes the garage)
    public void ConfirmSelection()
    {
        PlayerPrefs.SetInt(SelectedKey, current);
        PlayerPrefs.SetString(SelectedNameKey, cars[current].carName);
        PlayerPrefs.Save();
    }
}
