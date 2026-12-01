using System.IO.MemoryMappedFiles;

using ZeroStrap.Macros;

namespace ZeroStrap.UI.Utility
{
    /// <summary>
    /// The watcher menu's end of the conversation with the background macro host: is it alive, what is it doing, and the two
    /// commands. Every call is short and never throws; a host that is gone or crashed simply reads as "not running".
    /// </summary>
    public sealed class MacroHostClient
    {
        private const string LOG_IDENT = "MacroHostClient";

        private readonly string _prefix;

        public MacroHostClient(string prefix = MacroHostIpc.DefaultPrefix) => _prefix = prefix;

        /// <summary>True while the host process holds its marker object.</summary>
        public bool IsAlive()
        {
            try
            {
                if (!EventWaitHandle.TryOpenExisting(MacroHostIpc.AliveName(_prefix), out var handle))
                    return false;

                handle.Dispose();
                return true;
            }
            catch (Exception ex)
            {
                Log(ex);
                return false;
            }
        }

        /// <summary>The host's current counters, or null when no host runs (or it cannot be read).</summary>
        public MacroHostStatus? ReadStatus()
        {
            try
            {
                if (!IsAlive())
                    return null;

                using var file = MemoryMappedFile.OpenExisting(MacroHostIpc.StatusName(_prefix), MemoryMappedFileRights.Read);
                using var view = file.CreateViewAccessor(0, MacroHostStatus.Size, MemoryMappedFileAccess.Read);
                return MacroHostStatus.Decode(view.ReadInt64(0));
            }
            catch (Exception ex)
            {
                Log(ex);
                return null;
            }
        }

        /// <summary>Asks the host to stop the macros that are playing. False if there is no host to ask.</summary>
        public bool StopPlaying() => Signal(MacroHostIpc.StopPlayingName(_prefix));

        /// <summary>Asks the host to turn the macros off until the next launch. False if there is no host to ask.</summary>
        public bool TurnOff() => Signal(MacroHostIpc.TurnOffName(_prefix));

        private bool Signal(string name)
        {
            try
            {
                if (!EventWaitHandle.TryOpenExisting(name, out var handle))
                    return false;

                using (handle)
                    return handle.Set();
            }
            catch (Exception ex)
            {
                Log(ex);
                return false;
            }
        }

        private static void Log(Exception ex)
        {
            try { App.Logger.WriteException(LOG_IDENT, ex); } catch { }
        }
    }
}
