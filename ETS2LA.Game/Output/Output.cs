using ETS2LA.Logging;
using ETS2LA.Backend.Events;
using static ETS2LA.Translations.T;

using System.Diagnostics;
using System.IO.MemoryMappedFiles;
#if MACOS
// macOS has no /dev/shm, the plugins use POSIX shared memory there instead.
// MacSharedMemory has the same write calls as the accessor the other platforms use.
using ETS2LA.Game.Mac;
using MemoryMappedViewAccessor = ETS2LA.Game.Mac.MacSharedMemory;
#endif

namespace ETS2LA.Game.Output;

public class GameOutput
{
    private static readonly Lazy<GameOutput> _instance = new(() => new GameOutput());
    public static GameOutput Current => _instance.Value;
    public string EventString = "ETS2LA.Game.Output.ControlEvent";

    public Dictionary<string, ControlChannel> Channels = new Dictionary<string, ControlChannel>();

    // Example:
    // "steering" : [(0.5, 1.0), (0.2, 0.5)]
    // Where the first value is the weight and the second value is the control value.
    // The channel itself doesn't matter, just their weights.
    private Dictionary<string, List<Tuple<float, float>>> curFrameFloats = new Dictionary<string, List<Tuple<float, float>>>();
    private float TickRate = 1f / 60f;

    private Stopwatch SinceTriedMemoryAccess = new Stopwatch();
    #if MACOS
    // ETS2LAPlugin doesn't exist for macOS (yet), so there the legacy controller
    // alone is enough. Steering and pedals go through it when modern is missing.
    private bool MemoryAccessAvailable => legacyAccessor != null;
    private readonly Stopwatch SinceReopenedMemory = Stopwatch.StartNew();

    // The legacy controller has no timestamps like modern does, it keeps applying
    // the last value it was given. So on macOS we have to take our hands off the
    // wheel ourselves: when nothing asks for steering / pedals anymore, and when
    // the app goes away.
    private bool legacySteeringWritten = false;
    private bool legacyAccelerationWritten = false;
    private volatile bool outputsReleased = false;
    #else
    private bool MemoryAccessAvailable => legacyAccessor != null && modernAccessor != null;
    #endif
    private bool IsReset = false;

    // Legacy uses a virtual controller provided through the SCSControls plugin. This
    // system works the same as SteamInput for example.

    string legacyMapName = "Local\\SCSControls";
    string legacyMapNameLinux = "/dev/shm/SCS/SCSControls";
    string legacyMapNameMac = "/SCSControls";
    int legacyMapSize = 0;
    Dictionary<string, int> legacyShmOffsets = new Dictionary<string, int>();
    MemoryMappedFile? legacyMmf = null;
    MemoryMappedViewAccessor? legacyAccessor = null;

    // Modern uses ETS2LAPlugin to write directly to the game's memory. This does
    // not however work on all devices, and it doesn't provide such an extensive list
    // of controls as the legacy system does.

    string modernMapName = "Local\\ETS2LAPluginInput";
    string modernMapNameLinux = "/dev/shm/ETS2LAPluginInput";
    string modernMapNameMac = "/ETS2LAPluginInput";
    int modernMapSize = 26;
    MemoryMappedFile? modernMmf = null;
    MemoryMappedViewAccessor? modernAccessor = null;

    public GameOutput()
    {
        // Calculate the memory offsets for each of the variables
        // for legacy mode.
        int boolSize = sizeof(bool);
        int floatSize = sizeof(float);

        int offset = 0;
        foreach (var field in typeof(ControlVariables).GetFields())
        {
            legacyShmOffsets[field.Name] = offset;
            if (field.FieldType == typeof(bool?))
                offset += boolSize;
            else if (field.FieldType == typeof(float?))
                offset += floatSize;
        }
        legacyMapSize = offset;

        #if MACOS
        AppDomain.CurrentDomain.ProcessExit += (_, _) => ReleaseOutputsOnExit();
        // A signal (kill, log out, shut down) ends the process without the event
        // above ever being raised, so the signals are listened for as well. The
        // process still ends afterwards: the handler does not cancel the signal.
        foreach (var signal in new[] { System.Runtime.InteropServices.PosixSignal.SIGTERM, System.Runtime.InteropServices.PosixSignal.SIGINT,
                                       System.Runtime.InteropServices.PosixSignal.SIGHUP, System.Runtime.InteropServices.PosixSignal.SIGQUIT })
            exitSignals.Add(System.Runtime.InteropServices.PosixSignalRegistration.Create(signal, _ => ReleaseOutputsOnExit()));
        #endif

        SinceTriedMemoryAccess.Start();
        TryOpenMemory();
        // Then we start listening to events and spin up the update thread.
        Events.Current.Subscribe<ControlEvent>(EventString, OnControlEvent);
        Task.Factory.StartNew(Tick, TaskCreationOptions.LongRunning);
    }

    private void TryOpenMemory()
    {
        if (MemoryAccessAvailable)
            return;

        float secondsSinceLastTry = (float)SinceTriedMemoryAccess.Elapsed.TotalSeconds;
        if (secondsSinceLastTry < 5f)
            return;

        try
        {
            #if MACOS
                OpenMemoryMac();
            #else
            #if WINDOWS
                legacyMmf = MemoryMappedFile.OpenExisting(legacyMapName);
                modernMmf = MemoryMappedFile.OpenExisting(modernMapName);
            # else
                legacyMmf = MemoryMappedFile.CreateFromFile(legacyMapNameLinux);
                modernMmf = MemoryMappedFile.CreateFromFile(modernMapNameLinux);
            # endif
            legacyAccessor = legacyMmf.CreateViewAccessor(0, legacyMapSize, MemoryMappedFileAccess.Write);
            modernAccessor = modernMmf.CreateViewAccessor(0, modernMapSize, MemoryMappedFileAccess.ReadWrite);
            #endif
        } 
        catch
        {
            // Logging.Logger.Error("Failed to open memory: " + ex.Message);
            legacyAccessor = null;
            modernAccessor = null;
        }

        Logging.Logger.Debug(MemoryAccessAvailable ? _("Successfully opened memory for output.")
                                                  : _("Memory not available for output, please ensure the game is running and reinstall the SDK if necessary."));
        SinceTriedMemoryAccess.Restart();
    }

    #if MACOS
    // Kept alive for as long as the app runs.
    private readonly List<System.Runtime.InteropServices.PosixSignalRegistration> exitSignals = new();

    private void ReleaseOutputsOnExit()
    {
        // Runs on the signal thread: anything thrown here would turn a plain "end"
        // into a crash report.
        try
        {
            ReleaseOutputs();
            // The log is only written out every few seconds; without this the last
            // lines, the one from above included, are lost when the process is ended.
            ETS2LA.Logging.LogFileWriter.Current.Save();
        }
        catch { }
    }

    /// <summary>
    ///  Centres the steering and lets go of every other control, and stops writing
    ///  for good. Used when the app exits or hits a fatal error, otherwise the game
    ///  would keep steering with the last value until ETS2LA is started again.
    /// </summary>
    public void ReleaseOutputs()
    {
        // Logged once, so that a look at the log shows the controls were let go.
        // Reached on a window close, Quit, Dock > Quit and log out (through the
        // window's terminate hook), on a signal and on a fatal error.
        if (!outputsReleased)
            Logger.Info("Controls released.");
        outputsReleased = true;

        // Give a frame that's already underway the time to finish, so it can't
        // write over the zeros below.
        Thread.Sleep(50);

        var legacy = legacyAccessor;
        var modern = modernAccessor;
        try
        {
            if (legacy != null)
            {
                foreach (var field in typeof(ControlVariables).GetFields())
                {
                    if (field.FieldType == typeof(float?))
                        WriteFloat(legacy, legacyShmOffsets[field.Name], 0);
                    else if (field.FieldType == typeof(bool?))
                        WriteBool(legacy, legacyShmOffsets[field.Name], false);
                }
            }

            if (modern != null)
            {
                WriteBool(modern, 4, false);
                WriteBool(modern, 17, false);
            }
        }
        catch (ObjectDisposedException) { }
    }

    private void OpenMemoryMac()
    {
        legacyAccessor = MacSharedMemory.OpenExisting(legacyMapNameMac, legacyMapSize, writable: true);

        // Modern is optional on macOS, we can drive with just the legacy controller.
        try { modernAccessor = MacSharedMemory.OpenExisting(modernMapNameMac, modernMapSize, writable: true); }
        catch (FileNotFoundException) { modernAccessor = null; }
    }

    /// <summary>
    ///  The plugins replace their shared memory when the game restarts, and unlike
    ///  a file in /dev/shm we'd keep writing to the old one forever. So just like
    ///  the SDK readers we open the memory again every now and then.
    /// </summary>
    private void ReopenMemoryMac()
    {
        var oldLegacy = legacyAccessor;
        var oldModern = modernAccessor;
        legacyAccessor = null;
        modernAccessor = null;

        try { OpenMemoryMac(); }
        catch
        {
            // Game closed. The normal retry in TryOpenMemory takes over from here.
            legacyAccessor = null;
            modernAccessor = null;
            SinceTriedMemoryAccess.Restart();
        }

        // A toggle (see ToggleBool) might still be holding the old mapping for a
        // moment, so don't pull it out from under it.
        Task.Delay(2000).ContinueWith(_ =>
        {
            oldLegacy?.Dispose();
            oldModern?.Dispose();
        });
    }

    private void ToggleBoolMac(string name)
    {
        // Capture the accessor now, the field can be swapped by ReopenMemoryMac
        // before the task gets to run.
        var accessor = legacyAccessor;
        if (accessor == null)
            return;

        int offset = legacyShmOffsets[name];
        Task.Run(() => ToggleBool(accessor, offset));
    }
    #endif

    public void OnControlEvent(ControlEvent controlEvent)
    {
        string channel = controlEvent.ChannelDefinition.Id;
        if (!Channels.ContainsKey(channel))
        {
            Channels[channel] = new ControlChannel{
                Definition = controlEvent.ChannelDefinition,
                Properties = controlEvent.Properties,
                Variables = controlEvent.Variables
            };
        }
        else if (controlEvent.Variables == null || controlEvent.Properties == null)
        {
            Channels.Remove(channel);
        }
        else
        {
            Channels[channel].Properties = controlEvent.Properties;
            Channels[channel].Variables = controlEvent.Variables;
            Channels[channel].LastUpdate.Restart();
            Channels[channel].BoolsProcessed = false;
        }
    }

    private void ResetOutputs()
    {        
        if (!MemoryAccessAvailable)
            return;

        if (IsReset)
            return;
        
        if (legacyAccessor != null)
        {
            foreach (var field in typeof(ControlVariables).GetFields())
            {
                if (field.FieldType == typeof(float?))
                {
                    WriteFloat(legacyAccessor!, legacyShmOffsets[field.Name], 0);
                }
                else if (field.FieldType == typeof(bool?))
                {
                    WriteBool(legacyAccessor!, legacyShmOffsets[field.Name], false);
                }
            }
            legacyAccessor.Flush();
        }

        if(modernAccessor != null)
        {
            WriteFloat(modernAccessor, 0, 0);
            WriteBool(modernAccessor, 4, false);
            WriteDouble(modernAccessor, 5, 0);
            WriteFloat(modernAccessor, 13, 0);
            WriteBool(modernAccessor, 17, false);
            WriteDouble(modernAccessor, 18, 0);
            
            modernAccessor.Flush();
        }

        IsReset = true;
        Logging.Logger.Debug("Reset outputs to default values.");
    }

    private void ToggleBool(MemoryMappedViewAccessor accessor, int offset)
    {
        WriteBool(accessor, offset, true);
        Thread.Sleep(50);
        WriteBool(accessor, offset, false);
    }

    private void WriteBool(MemoryMappedViewAccessor accessor, int offset, bool value)
    {
        accessor.Write(offset, value);
    }

    private void WriteFloat(MemoryMappedViewAccessor accessor, int offset, float value)
    {
        accessor.Write(offset, value);
    }

    private void WriteDouble(MemoryMappedViewAccessor accessor, int offset, double value)
    {
        accessor.Write(offset, value);
    }

    private void ProcessChannel(ControlChannel channel)
    {
        var boolType = channel.Properties.BooleanType;
        var weight = channel.Properties.Weight;

        foreach (var prop in typeof(ControlVariables).GetFields())
        {
            var value = prop.GetValue(channel.Variables);
            if (value != null)
            {
                if (prop.FieldType == typeof(bool?) && !channel.BoolsProcessed)
                {
                    bool boolValue = (bool)value;
                    if(boolValue && boolType == ControlBooleanType.TrueToToggle)
                        #if MACOS
                        ToggleBoolMac(prop.Name);
                        #else
                        Task.Run(() => ToggleBool(legacyAccessor!, legacyShmOffsets[prop.Name]));
                        #endif
                    else
                        WriteBool(legacyAccessor!, legacyShmOffsets[prop.Name], boolValue);
                }

                if (prop.FieldType == typeof(float?))
                {
                    float floatValue = (float)value;

                    string propName = prop.Name;
                    if (propName == "aforward" || propName == "abackward")
                        propName = "acceleration";

                    if (!curFrameFloats.ContainsKey(propName))
                        curFrameFloats[propName] = new List<Tuple<float, float>>();

                    curFrameFloats[propName].Add(new Tuple<float, float>(weight, floatValue));
                }
            }
        }

        channel.BoolsProcessed = true;
    }

    public void Tick()
    {
        Stopwatch tickTimer = Stopwatch.StartNew();
        while(true)
        {
            double timeLeft = TickRate - tickTimer.Elapsed.TotalSeconds;
            if (timeLeft > 0 && timeLeft < TickRate)
            {
                if (timeLeft * 1000 > 0.5)
                {
                    Thread.Sleep((int)(timeLeft * 1000));
                    continue;
                }
            }

            // These || need to be added to silence warnings...
            // If someone knows how to make the compiler understand that MemoryAccessAvailable ensures
            // that the accessors are not null, then please tell me.
            #if MACOS
            if (outputsReleased)
            {
                tickTimer.Restart();
                continue;
            }

            if (!MemoryAccessAvailable || legacyAccessor == null)
            #else
            if (!MemoryAccessAvailable || legacyAccessor == null || modernAccessor == null)
            #endif
            {
                TryOpenMemory();
                tickTimer.Restart();
                continue;
            }

            #if MACOS
            if (SinceReopenedMemory.Elapsed.TotalSeconds > 1.0)
            {
                SinceReopenedMemory.Restart();
                ReopenMemoryMac();
                if (legacyAccessor == null)
                {
                    tickTimer.Restart();
                    continue;
                }
            }
            #endif

            if(Channels.Count == 0)
            {
                if (!IsReset)
                    ResetOutputs();
                
                tickTimer.Restart();
                continue;
            }

            IsReset = false;
            try
            {
                foreach (var channel in Channels.Values)
                {
                    if (channel.Properties == null || channel.Variables == null)
                        continue;

                    if (channel.LastUpdate.Elapsed.TotalSeconds > channel.Definition.Timeout)
                    {
                        Channels.Remove(channel.Definition.Id);
                        continue;
                    }

                    ProcessChannel(channel);
                }
            } catch {}

            #if MACOS
            bool legacySteeringThisFrame = false;
            bool legacyAccelerationThisFrame = false;
            #endif

            double time = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0;
            foreach (var kvp in curFrameFloats)
            {
                string propName = kvp.Key;
                List<Tuple<float, float>> values = kvp.Value;

                float totalWeight = values.Sum(v => v.Item1);
                float weightedValue = values.Sum(v => v.Item1 * v.Item2) / totalWeight;
                weightedValue = Math.Clamp(weightedValue, -1f, 1f);

                if(propName == "steering")
                {
                    #if MACOS
                    if (modernAccessor == null)
                    {
                        // No ETS2LAPlugin, steer through the legacy controller instead.
                        // The sign is flipped compared to modern, same as when upstream
                        // last wrote steering to legacy (f0fc3dca).
                        WriteFloat(legacyAccessor, legacyShmOffsets["steering"], -weightedValue);
                        legacySteeringThisFrame = true;
                        continue;
                    }
                    #endif
                    WriteFloat(modernAccessor, 0, weightedValue);
                    WriteBool(modernAccessor, 4, weightedValue != 0.0f);
                    WriteDouble(modernAccessor, 5, time);
                }
                else if (propName == "acceleration")
                {
                    #if MACOS
                    if (GameSettings.Current.EnableModernOutputForPedals && modernAccessor != null)
                    #else
                    if (GameSettings.Current.EnableModernOutputForPedals) 
                    #endif
                    {
                        WriteFloat(modernAccessor, 13, weightedValue);
                        WriteBool(modernAccessor, 17, weightedValue != 0.0f);
                        WriteDouble(modernAccessor, 18, time);
                    }
                    else 
                    {
                        #if MACOS
                        legacyAccelerationThisFrame = true;
                        #endif
                        if (weightedValue > 0)
                        {
                            WriteFloat(legacyAccessor, legacyShmOffsets["aforward"], weightedValue);
                            WriteFloat(legacyAccessor, legacyShmOffsets["abackward"], 0);
                        }
                        else
                        {
                            WriteFloat(legacyAccessor, legacyShmOffsets["abackward"], -weightedValue);
                            WriteFloat(legacyAccessor, legacyShmOffsets["aforward"], 0);
                        }
                    }
                }
                else
                {
                    WriteFloat(legacyAccessor!, legacyShmOffsets[propName], weightedValue);
                }
            }

            #if MACOS
            // Nobody asked for steering / pedals this frame but somebody did last frame
            // (lane assist got turned off while cruise control is still on for example).
            // Let go, otherwise the game keeps the last value.
            if (legacySteeringWritten && !legacySteeringThisFrame)
                WriteFloat(legacyAccessor, legacyShmOffsets["steering"], 0);
            if (legacyAccelerationWritten && !legacyAccelerationThisFrame)
            {
                WriteFloat(legacyAccessor, legacyShmOffsets["aforward"], 0);
                WriteFloat(legacyAccessor, legacyShmOffsets["abackward"], 0);
            }
            legacySteeringWritten = legacySteeringThisFrame;
            legacyAccelerationWritten = legacyAccelerationThisFrame;

            modernAccessor?.Flush();
            #else
            modernAccessor.Flush();
            #endif
            legacyAccessor.Flush();

            curFrameFloats.Clear();
            tickTimer.Restart();
        }

    }
}