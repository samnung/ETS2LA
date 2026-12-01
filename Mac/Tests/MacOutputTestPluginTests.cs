using ETS2LA.Game.Output;

namespace ETS2LA.Mac.Tests;

/// <summary>
///  The sequence the Mac Output Test plugin sends. In ETS2LA braking is a
///  negative "aforward": both pedal fields are folded into one acceleration
///  value, so a positive "abackward" would accelerate.
/// </summary>
public class MacOutputTestPluginTests
{
    [Fact]
    public void Drive_phase_steers_and_applies_light_throttle()
    {
        ControlVariables? command = global::MacOutputTest.MacOutputTest.CommandAt(1.0);

        Assert.NotNull(command);
        Assert.Equal(0.3f, command!.steering!.Value, 3); // a quarter of the 4 s period: full swing
        Assert.Equal(0.3f, command.aforward);
        Assert.Null(command.abackward);
    }

    [Fact]
    public void Brake_phase_commands_negative_acceleration()
    {
        ControlVariables? command = global::MacOutputTest.MacOutputTest.CommandAt(11.0);

        Assert.NotNull(command);
        Assert.Equal(0f, command!.steering);
        Assert.Equal(-0.5f, command.aforward);
        Assert.Null(command.abackward);
    }

    [Fact]
    public void After_the_sequence_nothing_is_sent()
    {
        Assert.Null(global::MacOutputTest.MacOutputTest.CommandAt(12.5));
    }
}
