using System;
using UnityEngine;

namespace MyGame.Network
{
    public sealed partial class Player
    {
        private bool bot;
        private bool trace;
        private float nextTrace;

        private void Awake()
        {
            string[] args = Environment.GetCommandLineArgs();
            bot = Array.IndexOf(args, "-bot") >= 0;
            trace = Array.IndexOf(args, "-trace") >= 0;
        }

        public override void OnStartClient()
        {
            Debug.Log($"[Player] spawn on client id={NetworkObject.ObjectId} owner={NetworkObject.OwnerId} mine={NetworkObject.IsOwner} pos={transform.position}");
        }

        private void Update()
        {
            if (!trace || Time.time < nextTrace)
            {
                return;
            }

            nextTrace = Time.time + 2f;
            Debug.Log($"[Pos] id={NetworkObject.ObjectId} owner={NetworkObject.OwnerId} pos={transform.position}");
        }

        partial void GatherInput()
        {
            if (bot)
            {
                float time = Time.time;
                x = Mathf.Cos(time);
                z = Mathf.Sin(time);
                jump = Mathf.Repeat(time, 1.5f) < 0.1f;
                return;
            }

            UnityEngine.Vector3 move = UnityEngine.Quaternion.Euler(0f, PlayerCamera.Yaw, 0f) * new UnityEngine.Vector3(Input.GetAxisRaw("Horizontal"), 0f, Input.GetAxisRaw("Vertical"));
            x = move.x;
            z = move.z;
            jump = Input.GetKey(KeyCode.Space);
        }
    }
}
