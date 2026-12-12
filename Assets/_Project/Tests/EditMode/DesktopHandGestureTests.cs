using AICompanion.Core;
using NUnit.Framework;
using UnityEngine;

namespace AICompanion.Tests.EditMode
{
    /// <summary>JUH-265: the desktop hand gesture and its cancellation contract.</summary>
    public sealed class DesktopHandGestureTests
    {
        [Test]
        public void StationaryPress_HoldsOnceAndLetsGoOnce()
        {
            var gesture = new DesktopHandGesture();
            var press = gesture.Press(new Vector2(100, 100));
            Assert.IsTrue(press.HoldStarted);
            Assert.AreEqual(DesktopHandPhase.Pressed, press.Phase);

            Assert.IsFalse(gesture.Move(new Vector2(102, 101), 1f).DragStarted);
            var release = gesture.Release();
            Assert.IsTrue(release.LetGo);
            Assert.AreEqual(DesktopHandEnd.Released, release.End);
            Assert.AreEqual(DesktopHandPhase.Idle, gesture.Phase);

            Assert.IsFalse(gesture.Release().LetGo);
            Assert.IsFalse(gesture.Release().HoldStarted);
        }

        [Test]
        public void MovementPastTheScaledThreshold_StartsDragOnce()
        {
            var gesture = new DesktopHandGesture();
            gesture.Press(new Vector2(100, 100));
            Assert.IsFalse(gesture.Move(new Vector2(104, 100), 1f).DragStarted);
            Assert.IsTrue(gesture.Move(new Vector2(107, 100), 1f).DragStarted);
            Assert.IsFalse(gesture.Move(new Vector2(140, 100), 1f).DragStarted);
            Assert.IsTrue(gesture.Release().LetGo);
        }

        [Test]
        public void Threshold_ScalesWithDpi()
        {
            var normal = new DesktopHandGesture();
            normal.Press(Vector2.zero);
            Assert.IsTrue(normal.Move(new Vector2(7, 0), 1f).DragStarted);

            var hidpi = new DesktopHandGesture();
            hidpi.Press(Vector2.zero);
            Assert.IsFalse(hidpi.Move(new Vector2(7, 0), 2f).DragStarted);
            Assert.IsTrue(hidpi.Move(new Vector2(13, 0), 2f).DragStarted);
        }

        [Test]
        public void ReleaseOutsideTheHandStillEndsTheGesture()
        {
            var region = DesktopHandHitRegion.Around(new Vector2(200, 300), new Vector2(80, 120), 1f);
            var gesture = new DesktopHandGesture();
            gesture.Press(new Vector2(200, 300));
            var outside = new Vector2(600, 500);
            Assert.IsFalse(region.Contains(outside));
            var release = gesture.Release();
            Assert.IsTrue(release.LetGo);
            Assert.AreEqual(DesktopHandEnd.Released, release.End);
        }

        [Test]
        public void CaptureLossEscapePersonaAndLayout_CancelAndReleaseOnce()
        {
            foreach (var reason in new[]
                     {
                         DesktopHandCancel.CaptureLost,
                         DesktopHandCancel.Escape,
                         DesktopHandCancel.PersonaChanged,
                         DesktopHandCancel.LayoutChanged,
                         DesktopHandCancel.Disabled,
                     })
            {
                var gesture = new DesktopHandGesture();
                gesture.Press(new Vector2(10, 10));
                var cancel = gesture.Cancel(reason);
                Assert.AreEqual(DesktopHandEnd.Cancelled, cancel.End, reason.ToString());
                Assert.AreEqual(reason, cancel.Cancel, reason.ToString());
                Assert.IsTrue(cancel.LetGo, reason.ToString());
                Assert.AreEqual(DesktopHandPhase.Idle, gesture.Phase);
                Assert.IsFalse(gesture.Cancel(reason).LetGo, "cancel emits once");
            }
        }

        [Test]
        public void HitRegion_BlocksOnlyTheOfferedHandArea()
        {
            var region = DesktopHandHitRegion.Around(new Vector2(100, 100), new Vector2(40, 60), 1f);
            Assert.IsTrue(region.Contains(new Vector2(100, 100)));
            Assert.IsTrue(region.Contains(new Vector2(81, 71)));
            Assert.IsFalse(region.Contains(new Vector2(60, 60)));
            Assert.IsFalse(region.Contains(new Vector2(150, 100)));
        }
    }
}
