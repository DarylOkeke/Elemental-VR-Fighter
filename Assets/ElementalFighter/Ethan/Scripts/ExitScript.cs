using UnityEngine;

public class QuitManager : MonoBehaviour
{
    void Update()
    {
        // Optional: Quit when pressing the Escape key
        //if (Input.GetKeyDown(KeyCode.Escape))
        //{
       //     QuitGame();
       // }
    }

    // Call this from a UI Button's OnClick() event
    public void QuitGame()
    {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }
}
