using UnityEngine;
using UnityEngine.SceneManagement;

public class Button : MonoBehaviour
{
    public void LoadScene(string sceneName)
    {
        Debug.Log("LoadScene called with: '" + sceneName + "'");

        if (sceneName == "Level 1")
        {
            // Starting from the menu always means a fresh first day.
            // The menu music keeps playing, MusicShit just fades it down to a quiet level.
            BattleBusSpawner.ResetDays();
        }

        SceneManager.LoadScene(sceneName);
    }

    public void Quit()
    {
        if (MusicShit.Instance != null)
        {
            MusicShit.Instance.StopMusic();
        }

        Application.Quit();
    }
}
