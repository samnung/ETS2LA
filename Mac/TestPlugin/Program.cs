using System.Diagnostics;

using ETS2LA.Backend.Events;
using ETS2LA.Game.Output;
using ETS2LA.Logging;
using ETS2LA.Shared;

namespace MacOutputTest
{
    /// <summary>
    ///  Sends a fixed, short sequence of steering and pedal commands when enabled,
    ///  so you can watch the truck and confirm ETS2LA's output reaches the game:
    ///
    ///   0 - 10 s   steering swings left and right (period 4 s), light throttle
    ///  10 - 12 s   steering centred, brake
    ///  after 12 s  nothing, outputs reset
    ///
    ///  Use it parked on an empty, straight road. Disable and enable it to run again.
    /// </summary>
    public class MacOutputTest : Plugin
    {
        public override PluginInformation Info => new PluginInformation
        {
            Id = "local.macoutputtest",
            Name = "Mac Output Test",
            Description = "Steers left and right and drives forward for 10 seconds, then brakes. For checking ETS2LA's output on macOS.",
            Version = "1.0.0",
            AuthorName = "Local",
        };

        public override float TickRate => 20f;

        private const double DriveSeconds = 10.0;
        private const double BrakeSeconds = 2.0;
        private const double SteeringPeriodSeconds = 4.0;
        private const float SteeringAmplitude = 0.3f;

        private readonly ControlChannelDefinition _channel = new ControlChannelDefinition { Id = "MacOutputTest" };
        private readonly Stopwatch _sinceEnabled = new Stopwatch();
        private string _phase = "";
        private int _lastSteeringSign = 0;

        public override void OnEnable()
        {
            base.OnEnable();
            _phase = "";
            _lastSteeringSign = 0;
            _sinceEnabled.Restart();
        }

        /// <summary>
        ///  What to send a given number of seconds after the plugin was enabled,
        ///  or null once the sequence is over.
        /// </summary>
        public static ControlVariables? CommandAt(double seconds)
        {
            if (seconds < DriveSeconds)
            {
                float steering = SteeringAmplitude * (float)Math.Sin(2 * Math.PI * seconds / SteeringPeriodSeconds);
                return new ControlVariables { steering = steering, aforward = 0.3f };
            }

            // Braking is a negative "aforward". ETS2LA folds both pedal fields into one
            // acceleration value, so a positive "abackward" would accelerate instead.
            if (seconds < DriveSeconds + BrakeSeconds)
                return new ControlVariables { steering = 0f, aforward = -0.5f };

            return null;
        }

        public override void Tick()
        {
            double seconds = _sinceEnabled.Elapsed.TotalSeconds;
            ControlVariables? command = CommandAt(seconds);

            if (command == null)
            {
                // Sending nothing lets the channel time out, and ETS2LA resets its outputs.
                SetPhase("done: sending nothing, outputs reset");
                return;
            }

            if (seconds < DriveSeconds)
            {
                SetPhase("driving: steering swings left and right, light throttle");
                LogSteeringSign(command.steering ?? 0f);
            }
            else
            {
                SetPhase("braking: steering centred");
            }

            Send(command);
        }

        private void Send(ControlVariables variables)
        {
            Events.Current.Publish<ControlEvent>(GameOutput.Current.EventString, new ControlEvent
            {
                ChannelDefinition = _channel,
                Variables = variables
            });
        }

        private void SetPhase(string phase)
        {
            if (phase == _phase)
                return;

            _phase = phase;
            Logger.Info($"Mac Output Test - {phase}");
        }

        // Logged once per change of direction, so what the truck does can be
        // matched against what was commanded.
        private void LogSteeringSign(float steering)
        {
            int sign = Math.Sign(steering);
            if (sign == 0 || sign == _lastSteeringSign)
                return;

            _lastSteeringSign = sign;
            Logger.Info(sign > 0 ? "Mac Output Test - steering > 0" : "Mac Output Test - steering < 0");
        }
    }
}
