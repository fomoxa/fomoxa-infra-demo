using System;
using System.Numerics;
using Fomoxa.Networking;
using Fomoxa.Networking.Standalone;
using FomoxaStateModels;
using Generated;
using MyGame.Network;
using MyGame.Network.Models;

namespace MockCluster
{
    internal sealed class BotEntity : StandaloneEntity
    {
        public BotEntity(Func<double> tickDelta)
            : this(new BotTransform(), new BotPlayer(tickDelta))
        {
        }

        private BotEntity(BotTransform transform, BotPlayer player)
            : base(FomoxaPrefabs.PlayerId, new EntityBehaviour[] { transform, player })
        {
            player.Entity = this;
            transform.OnPose = position => player.Replicated = position;
        }
    }

    internal sealed class BotTransform : EntityBehaviour, ITransformReceiver
    {
        public BotTransform()
        {
            SyncTransform(new TransformSync(new TransformSyncSettings(true, true, false, 0.01f, 0.1f, 0.01f)), this);
        }

        public Action<Vector3> OnPose { get; set; }

        public void ResetReceive()
        {
        }

        public void Receive(in TransformSample sample)
        {
            OnPose?.Invoke(sample.LocalPosition);
        }
    }

    internal sealed class BotPlayer : EntityBehaviour
    {
        private readonly Func<double> tickDelta;
        private float verticalSpeed;

        public BotPlayer(Func<double> tickDelta)
        {
            this.tickDelta = tickDelta;
        }

        public static Action<BotPlayer, MoveInput> Gather { get; set; }

        public Vector3? Replicated { get; set; }

        public StandaloneEntity Entity { get; set; }

        protected override void OnRegisterInput(NetworkInput input)
        {
            input.Use(MoveInputNetAdapter.Instance, GatherInput, Apply);
        }

        private void GatherInput(MoveInput input)
        {
            input.X = 0f;
            input.Z = 0f;
            input.Jump = false;
            Gather?.Invoke(this, input);
        }

        private void Apply(MoveInput input, InputContext context)
        {
            if (Entity == null)
            {
                return;
            }

            var direction = new Vector3(input.X, 0f, input.Z);
            float length = direction.Length();
            if (length > 1f)
            {
                direction /= length;
            }

            if (direction.LengthSquared() > 0.0001f)
            {
                Entity.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.Atan2(direction.X, direction.Z));
            }

            Vector3 position = Entity.Position;
            float x = position.X;
            float z = position.Z;
            float feet = position.Y - Course.HalfHeight;
            Course.Simulate(ref x, ref feet, ref z, ref verticalSpeed, direction.X, direction.Z, input.Jump, (float)tickDelta());
            Entity.Position = new Vector3(x, feet + Course.HalfHeight, z);
        }
    }
}
