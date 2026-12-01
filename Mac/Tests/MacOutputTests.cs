using ETS2LA.Backend.Events;
using ETS2LA.Game.Output;

namespace ETS2LA.Mac.Tests;

/// <summary>
///  Drives the real GameOutput against shm_writer playing the controller plugin.
///  GameOutput is a process-wide singleton, so these tests share one collection
///  and run one at a time.
/// </summary>
[Collection("GameOutput")]
public class MacOutputTests : IDisposable
{
    private const string ControllerMemoryName = "/SCSControls";

    private static readonly System.Reflection.FieldInfo[] Fields = typeof(ControlVariables).GetFields();

    private readonly ShmWriter _controller;
    private readonly CancellationTokenSource _publishing = new();

    public MacOutputTests()
    {
        _controller = new ShmWriter(ControllerMemoryName, LegacyMapSize(), OffsetOf("steering"));
    }

    public void Dispose()
    {
        _publishing.Cancel();
        Thread.Sleep(400); // let the channel time out so outputs reset before the next test
        _controller.Dispose();
    }

    // Same layout rule as GameOutput's constructor: fields in declaration order,
    // one byte per bool, four per float.
    private static int SizeOf(System.Reflection.FieldInfo field) =>
        field.FieldType == typeof(bool?) ? sizeof(bool) : field.FieldType == typeof(float?) ? sizeof(float) : 0;

    private static int LegacyMapSize() => Fields.Sum(SizeOf);

    private static int OffsetOf(string name) =>
        Fields.TakeWhile(field => field.Name != name).Sum(SizeOf);

    private void PublishFor(double seconds, ControlVariables variables)
    {
        var token = _publishing.Token;
        Task.Run(() =>
        {
            var definition = new ControlChannelDefinition { Id = "MacOutputTests" };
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

        Assert.Contains("in=-0.500000", _controller.WaitForLine(line => line.StartsWith("in=-0.5"), 10));
    }

    [Fact]
    public void Output_resumes_after_controller_memory_is_recreated()
    {
        _ = GameOutput.Current;
        PublishFor(10, new ControlVariables { steering = 0.5f });
        _controller.WaitForLine(line => line.StartsWith("in=-0.5"), 10);

        _controller.KillHard(); // the game crashed...
        _controller.Start();    // ...and was started again

        PublishFor(12, new ControlVariables { steering = 0.25f });
        Assert.Contains("in=-0.250000", _controller.WaitForLine(line => line.StartsWith("in=-0.25"), 12));
    }
}
