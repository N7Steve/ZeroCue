using System;
using System.Threading;

namespace ZeroCue.DataProbe.Services
{
    /// <summary>
    /// Ensures a single ZeroCue process per user session. Two instances would
    /// fight over the USB interfaces, create two virtual pads and overwrite each
    /// other's profiles. A second launch asks the running instance to show itself;
    /// a launch with <c>--exit</c> asks it to shut down cleanly (used by the updater).
    /// </summary>
    public sealed class SingleInstanceGuard : IDisposable
    {
        private const string MutexName = @"Local\ZeroCue.SingleInstance";
        private const string ShowEventName = @"Local\ZeroCue.ShowMainWindow";
        private const string ExitEventName = @"Local\ZeroCue.ExitRequested";
        private const string ExitArgument = "--exit";

        private readonly Mutex _mutex;
        private EventWaitHandle? _showEvent;
        private RegisteredWaitHandle? _registration;
        private EventWaitHandle? _exitEvent;
        private RegisteredWaitHandle? _exitRegistration;

        private SingleInstanceGuard(Mutex mutex)
        {
            _mutex = mutex;
        }

        public static SingleInstanceGuard? TryAcquire()
        {
            var mutex = new Mutex(initiallyOwned: false, MutexName);
            try
            {
                if (!mutex.WaitOne(0))
                {
                    mutex.Dispose();
                    return null;
                }
            }
            catch (AbandonedMutexException)
            {
                // The previous owner crashed; ownership passes to us.
            }

            return new SingleInstanceGuard(mutex);
        }

        public static bool IsExitRequest(string[]? args)
        {
            return args != null && Array.Exists(
                args,
                arg => string.Equals(arg, ExitArgument, StringComparison.OrdinalIgnoreCase));
        }

        public static void SignalExistingInstance()
        {
            SignalEvent(ShowEventName);
        }

        /// <summary>Asks the running instance to shut down through its normal exit path.</summary>
        public static void SignalExistingInstanceToExit()
        {
            SignalEvent(ExitEventName);
        }

        private static void SignalEvent(string eventName)
        {
            try
            {
                if (EventWaitHandle.TryOpenExisting(eventName, out var waitHandle))
                {
                    using (waitHandle)
                    {
                        waitHandle.Set();
                    }
                }
            }
            catch
            {
                // Best effort: the running instance may still be starting.
            }
        }

        /// <summary>Invokes <paramref name="onExitRequested"/> on a thread-pool thread when a <c>--exit</c> launch signals.</summary>
        public void ListenForExitRequests(Action onExitRequested)
        {
            _exitEvent ??= new EventWaitHandle(false, EventResetMode.AutoReset, ExitEventName);
            _exitRegistration?.Unregister(null);
            _exitRegistration = ThreadPool.RegisterWaitForSingleObject(
                _exitEvent,
                (_, _) => onExitRequested(),
                null,
                Timeout.Infinite,
                executeOnlyOnce: true);
        }

        /// <summary>Invokes <paramref name="onShowRequested"/> on a thread-pool thread when another launch signals.</summary>
        public void ListenForShowRequests(Action onShowRequested)
        {
            _showEvent ??= new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
            _registration?.Unregister(null);
            _registration = ThreadPool.RegisterWaitForSingleObject(
                _showEvent,
                (_, _) => onShowRequested(),
                null,
                Timeout.Infinite,
                executeOnlyOnce: false);
        }

        public static SingleInstanceGuard? Current { get; set; }

        public void Dispose()
        {
            _registration?.Unregister(null);
            _showEvent?.Dispose();
            _exitRegistration?.Unregister(null);
            _exitEvent?.Dispose();
            try { _mutex.ReleaseMutex(); } catch { }
            _mutex.Dispose();
        }
    }
}
