using System.Numerics;
using Fomoxa.Networking;
using MyGame.Network.Models;

namespace MyGame.Network
{
    [NetworkInputModel("MoveInput")]
    public sealed partial class Player : NetworkBehaviour
    {
        private float verticalSpeed;

        [NetworkInput]
        private float x;

        [NetworkInput]
        private float z;

        [NetworkInput]
        private bool jump;

        public int Steps { get; private set; }

        public override void OnStartServer()
        {
            Log.Info($"[Player] spawn on server id={NetworkObject.ObjectId} owner={NetworkObject.OwnerId}");
        }

        protected override void OnGatherInput() => GatherInput();

        protected override void OnApplyInput(InputContext context)
        {
            Vector3 direction = FomoxaMath.ClampLength(new Vector3(x, 0f, z), 1f);
            if (direction.LengthSquared() > 0.0001f)
            {
                NetworkObject.Rotation = FomoxaMath.LookRotation(direction, Vector3.UnitY);
            }

            Vector3 position = NetworkObject.Position;
            float positionX = position.X;
            float positionZ = position.Z;
            float feet = position.Y - Course.HalfHeight;
            Course.Simulate(ref positionX, ref feet, ref positionZ, ref verticalSpeed, direction.X, direction.Z, jump, (float)NetworkManager.TimeManager.TickDelta);
            NetworkObject.Position = new Vector3(positionX, feet + Course.HalfHeight, positionZ);

            if (verticalSpeed == 0f)
            {
                int step = Course.StepAt(positionX, positionZ, feet);
                if (step > Steps)
                {
                    Steps = step;
                }
            }
        }

        partial void GatherInput();
    }
}
