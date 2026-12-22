using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

[DefaultExecutionOrder(-150)]
public class MainMenu : MonoBehaviour
{
    [SerializeField] GameObject playButton;
    [SerializeField] GameObject firstSetting;
    [SerializeField] GameObject settingsButton;

    private MoveDirection held = MoveDirection.None;
    private float nextMove;
    private bool usingPad;

    private void Update()
    {
        var events = EventSystem.current;
        if (!events) return;
        var pad = Gamepad.current;
        if (pad == null || Keyboard.current?.anyKey.wasPressedThisFrame == true)
        {
            if (usingPad) events.sendNavigationEvents = true;
            usingPad = false;
            held = MoveDirection.None;
            return;
        }

        Vector2 axis = pad.dpad.ReadValue();
        if (axis == Vector2.zero) axis = pad.leftStick.ReadValue();
        MoveDirection direction = MoveDirection.None;
        if (Mathf.Max(Mathf.Abs(axis.x), Mathf.Abs(axis.y)) > (held == MoveDirection.None ? .55f : .35f))
        {
            if (Mathf.Abs(axis.y) >= Mathf.Abs(axis.x))
                direction = axis.y > 0 ? MoveDirection.Up : MoveDirection.Down;
            else direction = axis.x > 0 ? MoveDirection.Right : MoveDirection.Left;
        }

        bool confirm = pad.buttonSouth.wasPressedThisFrame;
        bool cancel = pad.buttonEast.wasPressedThisFrame;
        if (direction == MoveDirection.None && !confirm && !cancel)
        {
            held = MoveDirection.None;
            return;
        }

        // Own pad navigation so the UI module cannot also submit the same press.
        usingPad = true;
        events.sendNavigationEvents = false;
        bool inSettings = firstSetting && firstSetting.activeInHierarchy;
        if (inSettings && cancel)
        {
            firstSetting.GetComponentInParent<SettingsMenu>().CancelChanges();
            firstSetting.transform.parent.gameObject.SetActive(false);
            playButton.transform.parent.gameObject.SetActive(true);
            events.SetSelectedGameObject(settingsButton);
            return;
        }

        var current = events.currentSelectedGameObject;
        if (!current || !current.activeInHierarchy)
            events.SetSelectedGameObject(inSettings ? firstSetting : playButton);

        if (direction != MoveDirection.None && (direction != held || Time.unscaledTime >= nextMove))
        {
            nextMove = Time.unscaledTime + (direction == held ? .12f : .4f);
            var move = new AxisEventData(events) { moveDir = direction, moveVector = axis };
            ExecuteEvents.Execute(events.currentSelectedGameObject, move, ExecuteEvents.moveHandler);
        }
        held = direction;
        if (!confirm) return;
        ExecuteEvents.Execute(events.currentSelectedGameObject, new BaseEventData(events), ExecuteEvents.submitHandler);
        if (firstSetting && inSettings != firstSetting.activeInHierarchy)
            events.SetSelectedGameObject(inSettings ? settingsButton : firstSetting);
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