using System.Reflection;

using ETS2LA.Backend.Events;
using ETS2LA.Game.Output;

namespace ETS2LA.Mac.Tests;

/// <summary>
///  Drives the real GameOutput against shm_writer playing the controller plugin.
///  GameOutput is a process-wide singleton, so these tests share one collection
///  and run one at a time. The helper reports the float at one offset, chosen
///  per test class.
/// </summary>
public abstract class GameOutputTestBase : IDisposable
{
    private const string ControllerMemoryName = "/SCSControls";

    protected static readonly FieldInfo[] Fields = typeof(ControlVariables).GetFields();

    protected readonly ShmWriter Controller;
    private readonly CancellationTokenSource _publishing = new();

    protected GameOutputTestBase(string probedField)
    {
        Controller = new ShmWriter(ControllerMemoryName, LegacyMapSize(), OffsetOf(probedField));
    }

    public virtual void Dispose()
    {
        _publishing.Cancel();
        Thread.Sleep(400); // let the channels time out so outputs reset before the next test
        Controller.Dispose();
    }

    // Same layout rule as GameOutput's constructor: fields in declaration order,
    // one byte per bool, four per float.
    private static int SizeOf(FieldInfo field) =>
        field.FieldType == typeof(bool?) ? sizeof(bool) : field.FieldType == typeof(float?) ? sizeof(float) : 0;

    private static int LegacyMapSize() => Fields.Sum(SizeOf);

    private static int OffsetOf(string name) =>
        Fields.TakeWhile(field => field.Name != name).Sum(SizeOf);

    /// <summary>Publishes the variables on a channel every 50 ms, in the background.</summary>
    protected void PublishFor(double seconds, ControlVariables variables, string channel = "MacOutputTests")
    {
        var token = _publishing.Token;
        Task.Run(() =>
        {
            var definition = new ControlChannelDefinition { Id = channel };
            var timer = System.Diagnostics.Stopwatch.StartNew();
            while (!token.IsCancellationRequested && timer.Elapsed.TotalSeconds < seconds)
            {
                Events.Current.Publish<ControlEvent>(GameOutput.Current.EventString, new ControlEvent
                {
                    ChannelDefinition = definition,
                    Variables = variables
                });
                Thread.Sleep(50);
            }
        });
    }
}

[Collection("GameOutput")]
public class MacOutputTests : GameOutputTestBase
{
    public MacOutputTests() : base("steering") { }

    public override void Dispose()
    {
        // ReleaseOutputs is final in the app (it is for shutdown). Undo it here so
        // the other tests can keep using the same GameOutput.
        typeof(GameOutput)
            .GetField("outputsReleased", BindingFlags.Instance | BindingFlags.NonPublic)
            ?.SetValue(GameOutput.Current, false);
        base.Dispose();
    }

    [Fact]
    public void Layout_matches_the_controller_plugin()
    {
        // 276 inputs at the pinned commit of the controller plugin (legacy branch, 27a7b0a).
        Assert.Equal(276, Fields.Length);
    }

    [Fact]
    public void Steering_goes_to_the_controller_negated_when_plugin_input_is_absent()
    {
        _ = GameOutput.Current;
        PublishFor(10, new ControlVariables { steering = 0.5f });

        Assert.Contains("in=-0.500000", Controller.WaitForLine(line => line.StartsWith("in=-0.5"), 10));
    }

    [Fact]
    public void Output_resumes_after_controller_memory_is_recreated()
    {
        _ = GameOutput.Current;
        PublishFor(10, new ControlVariables { steering = 0.5f });
        Controller.WaitForLine(line => line.StartsWith("in=-0.5"), 10);

        Controller.KillHard(); // the game crashed...
        Controller.Start();    // ...and was started again

        PublishFor(12, new ControlVariables { steering = 0.25f });
        Assert.Contains("in=-0.250000", Controller.WaitForLine(line => line.StartsWith("in=-0.25"), 12));
    }

    [Fact]
    public void Steering_is_released_when_its_channel_ends_while_another_channel_is_alive()
    {
        _ = GameOutput.Current;
        // Something else keeps a channel alive the whole time, like cruise control would.
        PublishFor(20, new ControlVariables { clutch = 0.1f }, channel: "MacOutputTests.Other");
        // Steering stops after eight seconds, like lane assist being switched off.
        PublishFor(8, new ControlVariables { steering = 0.5f }, channel: "MacOutputTests.Steering");

        Controller.WaitForLine(line => line.StartsWith("in=-0.5"), 10);

        // The wheel has to come back to centre, not stay where it was left.
        Assert.Contains("in=0.000000", Controller.WaitForLine(line => line.StartsWith("in=0.000000") || line.StartsWith("in=-0.000000"), 10));
    }

    [Fact]
    public void ReleaseOutputs_centres_the_controller_and_stops_further_writes()
    {
        _ = GameOutput.Current;
        PublishFor(20, new ControlVariables { steering = 0.5f });
        Controller.WaitForLine(line => line.StartsWith("in=-0.5"), 10);

        GameOutput.Current.ReleaseOutputs(); // what the app does when it exits or hits a fatal error

        Controller.WaitForLine(line => line.StartsWith("in=0.000000") || line.StartsWith("in=-0.000000"), 3);
        // Still being published to, but nothing may be written any more.
        Assert.Throws<TimeoutException>(() => Controller.WaitForLine(line => line.StartsWith("in=-0.5"), 1.5));
    }
}

[Collection("GameOutput")]
public class MacOutputPedalTests : GameOutputTestBase
{
    public MacOutputPedalTests() : base("abackward") { }

    [Fact]
    public void Negative_acceleration_reaches_the_controller_as_brake()
    {
        _ = GameOutput.Current;
        PublishFor(10, new ControlVariables { aforward = -0.5f });

        Assert.Contains("in=0.500000", Controller.WaitForLine(line => line.StartsWith("in=0.5"), 10));
    }
}
