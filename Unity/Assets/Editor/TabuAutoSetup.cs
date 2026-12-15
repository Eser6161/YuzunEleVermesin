using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using TabuYuz.UnityGlue;

/// <summary>
/// Proje ilk açıldığında sahneye TabuGameController nesnesini kendisi ekler,
/// böylece elle GameObject oluşturmaya gerek kalmaz.
/// </summary>
[InitializeOnLoad]
public static class TabuAutoSetup
{
    static TabuAutoSetup()
    {
        EditorApplication.delayCall += Run;
    }

    private static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (Object.FindAnyObjectByType<TabuGameController>() != null) return;

        // Proje yeni bir bilgisayarda ilk kez açılınca Unity boş sahne gösterir: hazır sahne varsa onu aç, üzerine yazma.
        const string scenePath = "Assets/Scenes/TabuGame.unity";
        if (string.IsNullOrEmpty(SceneManager.GetActiveScene().path) && System.IO.File.Exists(scenePath))
        {
            EditorSceneManager.OpenScene(scenePath);
            return;
        }

        var go = new GameObject("TabuGame");
        go.AddComponent<TabuGameController>();

        Scene scene = SceneManager.GetActiveScene();
        if (string.IsNullOrEmpty(scene.path))
        {
            if (!AssetDatabase.IsValidFolder("Assets/Scenes")) AssetDatabase.CreateFolder("Assets", "Scenes");
            EditorSceneManager.SaveScene(scene, "Assets/Scenes/TabuGame.unity");
        }
        else
        {
            EditorSceneManager.SaveScene(scene);
        }
        Debug.Log("TabuGame nesnesi sahneye eklendi. Play'e basabilirsiniz.");
    }
}
