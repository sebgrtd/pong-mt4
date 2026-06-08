using UnityEngine;

namespace MMPong
{
    public static class MMPongRuntimeBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void CreateGame()
        {
            if (Object.FindAnyObjectByType<MMPongApp>() != null)
                return;

            var app = new GameObject("MMPong Runtime");
            Object.DontDestroyOnLoad(app);
            app.AddComponent<MMPongApp>();
        }
    }
}
// Triggering domain reload 3

