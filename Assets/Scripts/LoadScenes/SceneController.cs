using UnityEngine;
using UnityEngine.SceneManagement; // Necesario para cargar escenas

public class SceneController : MonoBehaviour
{
    // Esta función recibe el nombre de la escena y la carga
    public void LoadSceneByName(string sceneName)
    {
        SceneManager.LoadScene(sceneName);
    }
}