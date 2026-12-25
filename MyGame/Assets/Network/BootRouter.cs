using System;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MyGame.Network
{
    /// <summary>
    /// Placed in the lobby scene (the first scene of the build). The command-line modes that need no lobby
    /// (-pod, -host, -client) skip it and go straight to the Game scene.
    /// </summary>
    public sealed class BootRouter : MonoBehaviour
    {
        private void Start()
        {
            string[] args = Environment.GetCommandLineArgs();
            bool autojoin = Array.IndexOf(args, "-autojoin") >= 0;
            bool direct = Array.IndexOf(args, "-pod") >= 0
                || Array.IndexOf(args, "-host") >= 0
                || (!autojoin && Array.IndexOf(args, "-client") >= 0);

            if (direct)
            {
                SceneManager.LoadScene(MatchSession.GameScene);
            }
        }
    }
}
