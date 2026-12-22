using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

public class MainMenu : MonoBehaviour
{
    [SerializeField] GameObject playButton;
    [SerializeField] GameObject firstSetting;

    // Give the UI module a selection on startup and after switching panels.
    void LateUpdate()
    {
        var events = EventSystem.current;
        if (!events || Gamepad.current == null) return;
        var current = events.currentSelectedGameObject;
        if (current && current.activeInHierarchy) return;
        var target = firstSetting && firstSetting.activeInHierarchy ? firstSetting : playButton;
        if (target && target.activeInHierarchy) events.SetSelectedGameObject(target);
    }

    public void PlayGame()
    {
        SceneManager.LoadScene("Pine Ridge");
    }

    public void QuitGame()
    {
        Debug.Log("Game closed");
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }
}