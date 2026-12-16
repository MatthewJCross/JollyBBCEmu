using System.Windows.Threading;
using Jolly2DEngine.Core;
using Jolly2DEngine.Rendering.DirectX;
using JollyBBCEmu.Video;

namespace JollyBBCEmu.Game
{
    // Use Jolly2DEngine's direct image display for the emulated framebuffer.
    // A single image avoids the second scaling/centering transform of a sprite.
    internal sealed class JollyBBCEmuGame : JollyGame
    {
        private readonly DirectXControl view;
        private readonly Func<byte[], bool> getFrame;
        private readonly Func<bool> visible;
        private readonly byte[] pixels = new byte[BbcDisplay.Width * BbcDisplay.Height * 4];
        private byte[]? lastSubmitted;
        private string status = "Starting Jolly2DEngine framebuffer…";
        private int pending;
        private int stopped;
        private int forceFrame = 1;
        private long submittedFrames;

        public JollyBBCEmuGame(DirectXControl view, Func<byte[], bool> getFrame, Func<bool> visible)
        {
            this.view = view;
            this.getFrame = getFrame;
            this.visible = visible;
            GameLoopFPS = 50;
            RenderFPS = 50;
        }

        public string Status => Volatile.Read(ref status);

        public long SubmittedFrames => Interlocked.Read(ref submittedFrames);

        protected override void OnInitialize()
        {
            QueuePresent();
        }

        protected override void OnUpdate(JollyGameTime gameTime)
        {
            QueuePresent();
        }

        public void RequestFrame()
        {
            Interlocked.Exchange(ref forceFrame, 1);
        }

        private void QueuePresent()
        {
            if (Volatile.Read(ref stopped) != 0 || !visible() || Interlocked.Exchange(ref pending, 1) != 0)
            {
                return;
            }

            try
            {
                // DirectXControl belongs to the WPF dispatcher. Never synchronously
                // invoke it from a game worker: shutdown must not block the UI.
                view.Dispatcher.BeginInvoke(DispatcherPriority.Render, new Action(Present));
            }
            catch (Exception ex)
            {
                Volatile.Write(ref pending, 0);
                Volatile.Write(ref status, "DirectX update failed: " + ex.Message);
            }
        }

        private void Present()
        {
            try
            {
                if (Volatile.Read(ref stopped) != 0 || !visible())
                {
                    return;
                }

                if (!getFrame(pixels))
                {
                    Volatile.Write(ref status, "Jolly2DEngine / DirectX framebuffer getting ready");
                    return;
                }

                // The engine's direct-image API may retain its input. Hand it
                // an immutable snapshot, but only when pixels actually change.
                bool force = Interlocked.Exchange(ref forceFrame, 0) != 0;
                if (!force && lastSubmitted != null && pixels.AsSpan().SequenceEqual(lastSubmitted))
                {
                    return;
                }

                byte[] frame = (byte[])pixels.Clone();
                view.SetImage(frame, BbcDisplay.Width, BbcDisplay.Height);
                lastSubmitted = frame;
                Interlocked.Increment(ref submittedFrames);
                Volatile.Write(ref status, "Jolly2DEngine / DirectX framebuffer (point filtered, fit to window)");
            }
            catch (Exception ex)
            {
                Volatile.Write(ref status, "DirectX update failed: " + ex.Message);
            }
            finally
            {
                Volatile.Write(ref pending, 0);
            }
        }

        protected override void OnShutdown()
        {
            Volatile.Write(ref stopped, 1);
        }
    }
}
