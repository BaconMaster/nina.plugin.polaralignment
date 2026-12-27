using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using NINA.Plugins.PolarAlignment.OAPA;

namespace NINA.Plugins.PolarAlignment.Test {

    /// <summary>Go home drives one axis after the other: STOP has to end the whole sequence, not one leg.</summary>
    public class OapaStopDuringGoHomeTest {

        private sealed class Link : ISerialLink {
            public readonly List<string> Commands = new();
            private readonly Queue<string> pending = new();
            public float X;
            public float Y;
            public string State = "Idle";
            /// <summary>Off, the axis slows down after "!" and OnPoll says when it rests, as the firmware does.</summary>
            public bool StopsAtOnce = true;
            public Action OnPoll = () => { };
            public bool IsOpen => true;

            public void WriteLine(string text) {
                if (text == "?") {
                    OnPoll();
                    pending.Enqueue(string.Format(CultureInfo.InvariantCulture, "<{0}|MPos:{1:F2},{2:F2},0.00|V:1.3.7|>", State, X, Y));
                    pending.Enqueue("ok");
                    return;
                }
                Commands.Add(text);
                if (text.StartsWith("$J=G53X")) { State = "Run"; }
                if (text.StartsWith("$J=G53Y")) { Y = 0; }
                if (text == "!" && StopsAtOnce) { State = "Idle"; }
                pending.Enqueue("ok");
            }

            public string ReadLine() => pending.Dequeue();
            public void Dispose() { }
        }

        private sealed class Oapa : UniversalPolarAlignmentOAPA {
            public Oapa(ISerialLink link) : base(link) { }
        }

        private static async Task<(OapaTestVm vm, Link link)> AwayFromHome() {
            var link = new Link();
            var vm = new OapaTestVm { Hardware = new Oapa(link) };
            await vm.SetHome(CancellationToken.None);
            link.X = 5000f;
            link.Y = 5000f;
            link.Commands.Clear();
            return (vm, link);
        }

        [Test]
        public async Task StopOnTheAzimuthLeg_DoesNotStartTheAltitudeLeg() {
            var (vm, link) = await AwayFromHome();
            var moving = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            link.OnPoll = () => {
                if (link.State != "Run") { return; }
                link.X -= 100f;
                moving.TrySetResult();
            };

            var goingHome = vm.GoHome(CancellationToken.None);
            await moving.Task.WaitAsync(TimeSpan.FromSeconds(10));
            vm.StopMotionCommand.Execute(null);
            await goingHome.WaitAsync(TimeSpan.FromSeconds(10));

            link.Commands.Should().Contain("!");
            link.Commands.Should().NotContain(c => c.StartsWith("$J=G53Y"), "the user asked everything to stop");
            link.State.Should().Be("Idle");
            vm.IsNotMoving.Should().BeTrue("the panel is usable again");
        }

        [Test]
        public async Task StopWhileTheAxisSlowsDown_KeepsThePanelLockedUntilItRests() {
            var (vm, link) = await AwayFromHome();
            var moving = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var pollsToRest = 4;
            link.StopsAtOnce = false;
            link.OnPoll = () => {
                if (link.State != "Run") { return; }
                if (link.Commands.Contains("!") && --pollsToRest == 0) { link.State = "Idle"; return; }
                link.X -= 100f;
                moving.TrySetResult();
            };
            var stateWhenUnlocked = "";
            vm.PropertyChanged += (_, e) => {
                if (e.PropertyName == nameof(vm.IsNotMoving) && vm.IsNotMoving) { stateWhenUnlocked = link.State; }
            };

            var goingHome = vm.GoHome(CancellationToken.None);
            await moving.Task.WaitAsync(TimeSpan.FromSeconds(10));
            vm.StopMotionCommand.Execute(null);
            await goingHome.WaitAsync(TimeSpan.FromSeconds(10));

            stateWhenUnlocked.Should().Be("Idle", "Set home would save a position the axis is still leaving");
            link.Commands.Should().ContainSingle(c => c == "!");
            link.Commands.Should().NotContain(c => c.StartsWith("$J=G53Y"));
        }

        [Test]
        public async Task GoHomeAfterAStop_MovesBothAxes() {
            var (vm, link) = await AwayFromHome();
            var stopped = false;
            link.OnPoll = () => {
                if (link.State != "Run") { return; }
                if (stopped) { link.X = 0f; link.State = "Idle"; return; }
                link.X -= 100f;
            };
            var first = vm.GoHome(CancellationToken.None);
            vm.StopMotionCommand.Execute(null);
            await first.WaitAsync(TimeSpan.FromSeconds(10));
            stopped = true;
            link.Commands.Clear();

            await vm.GoHome(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(10));

            link.Commands.Should().HaveCount(2);
            link.Commands[0].Should().StartWith("$J=G53X");
            link.Commands[1].Should().StartWith("$J=G53Y");
        }
    }
}
