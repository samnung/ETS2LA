using ETS2LA.Game.Mac;
using ETS2LA.Game.Output;

namespace ETS2LA.Mac.Tests;

/// <summary>
///  Checks the app and the real controller plugin agree on the layout of the
///  shared memory, without the game. Shares the collection with the output
///  tests because both use the "/SCSControls" name.
/// </summary>
[Collection("GameOutput")]
public class MacControllerPluginTests
{
    private static readonly System.Reflection.FieldInfo[] Fields = typeof(ControlVariables).GetFields();

    private static int SizeOf(System.Reflection.FieldInfo field) =>
        field.FieldType == typeof(bool?) ? sizeof(bool) : field.FieldType == typeof(float?) ? sizeof(float) : 0;

    [Fact]
    public void Steering_written_by_the_app_reaches_the_plugin_as_the_steering_input()
    {
        using var host = PluginHost.StartControllerOrNull();
        if (host == null) return; // plugins not built on this machine, see Mac/plugins/build.sh

        int steeringIndex = Array.FindIndex(Fields, field => field.Name == "steering");
        int steeringOffset = Fields.Take(steeringIndex).Sum(SizeOf);

        using var memory = MacSharedMemory.OpenExisting("/SCSControls", Fields.Sum(SizeOf), true);
        memory.Write(steeringOffset, -0.5f);

        // Only the steering input may report the value, whatever its index is.
        string line = host.WaitForLine(l => l.StartsWith("event ") && l.EndsWith(" -0.500000"));
        Assert.Equal($"event {steeringIndex} -0.500000", line);
    }
}
