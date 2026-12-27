using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using NINA.Plugins.PolarAlignment.OAPA;

namespace NINA.Plugins.PolarAlignment.Test {

    /// <summary>Records what happens today: STOP on the azimuth leg of Go home, then the altitude leg.</summary>
    public class OapaStopDuringGoHomeTest {

        private sealed class Link : ISerialLink {
            public readonly List<string> Commands = new();
            private readonly Queue<string> pending = new();
            public float X;
            public float Y;
            public string State = "Idle";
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
                if (text == "!") { State = "Idle"; }
                pending.Enqueue("ok");
            }

            public string ReadLine() => pending.Dequeue();
            public void Dispose() { }
        }

        private sealed class Oapa : UniversalPolarAlignmentOAPA {
            public Oapa(ISerialLink link) : base(link) { }
        }

        [Test]
        public async Task StopOnTheAzimuthLeg_StillStartsTheAltitudeLeg() {
            var link = new Link();
            var vm = new OapaTestVm { Hardware = new Oapa(link) };
            await vm.SetHome(CancellationToken.None);
            link.X = 5000f;
            link.Y = 5000f;
            link.Commands.Clear();
            var polls = 0;
            link.OnPoll = () => {
                if (link.State != "Run") { return; }
                link.X -= 100f;
                polls++;
            };

            var goingHome = vm.GoHome(CancellationToken.None);
            while (polls < 2) { await Task.Delay(20); }
            vm.StopMotionCommand.Execute(null);
            await goingHome;

            Console.WriteLine("WIRE " + string.Join(" , ", link.Commands));
            link.Commands.Select(c => c.Length > 6 ? c.Substring(0, 7) : c).Should().Equal("$J=G53X", "!", "$J=G53Y");
        }
    }
}
