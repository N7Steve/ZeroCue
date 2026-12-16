using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Nefarius.ViGEm.Client;

namespace ZeroCue.DataProbe.Services
{
    public partial class ScufDeviceService
    {
        private async Task<bool> TryConnectWirelessAsync(bool autoConnect)
        {
            if (autoConnect)
            {
                var now = Stopwatch.GetTimestamp();
                if (now < Interlocked.Read(ref _nextWirelessAutoProbeTimestamp))
                {
                    return false;
                }
            }

            var connected = await TryConnectWirelessWinUsbAsync(autoConnect);
            if (connected)
            {
                Interlocked.Exchange(ref _nextWirelessAutoProbeTimestamp, 0);
                Interlocked.Exchange(ref _wirelessAutoProbeFailureCount, 0);
            }
            else if (autoConnect)
            {
                var failureCount = Interlocked.Increment(ref _wirelessAutoProbeFailureCount);
                var cooldownSeconds = failureCount switch
                {
                    1 => 2,
                    2 => 5,
                    3 => 10,
                    // Asking the receiver for its link state is one command, so it can be repeated sooner.
                    _ => _controllerNotLinked ? 10 : 30
                };
                var cooldownTicks = cooldownSeconds * (long)Stopwatch.Frequency;
                Interlocked.Exchange(ref _nextWirelessAutoProbeTimestamp, Stopwatch.GetTimestamp() + cooldownTicks);
                LogInput($"[WIRELESS-WINUSB] Siguiente intento automatico en {cooldownSeconds}s tras {failureCount} fallo(s) consecutivo(s).");
            }

            return connected;
        }

        private async Task<bool> TryConnectWirelessWinUsbAsync(bool autoConnect)
        {
            _wirelessSessionCts = new CancellationTokenSource();
            ResetWirelessRuntimeInputState();
            using var connectTimeoutCts = new CancellationTokenSource(TimeSpan.FromSeconds(95));
            using var connectLinkedCts = CancellationTokenSource.CreateLinkedTokenSource(_wirelessSessionCts.Token, connectTimeoutCts.Token);
            using var wiredUsbMonitorCts = new CancellationTokenSource();
            var ct = connectLinkedCts.Token;
            var canceledForWiredUsb = false;
            var wiredUsbMonitorTask = Task.Run(async () =>
            {
                while (!wiredUsbMonitorCts.IsCancellationRequested && !ct.IsCancellationRequested)
                {
                    // Hot-plug notifications wake this check at once; the 500 ms poll is the fallback.
                    await _wiredDuringWirelessProbeSignal.WaitAsync(500, wiredUsbMonitorCts.Token);
                    if (IsWiredUsbDevicePresent())
                    {
                        canceledForWiredUsb = true;
                        LogInput("[SYSTEM] USB cableado detectado durante probe wireless; cancelando wireless para priorizar USB.");
                        connectLinkedCts.Cancel();
                        break;
                    }
                }
            }, CancellationToken.None);

            try
            {
                if (!autoConnect)
                {
                    LogInput($"[WIRELESS-WINUSB] Buscando receiver WinUSB compatible identities={string.Join(',', DeviceProfile.WirelessReceiverIdentities.Select(identity => $"{identity.VendorId:X4}:{identity.ProductId:X4}{(identity.IsExperimental ? "[experimental]" : string.Empty)}[OUT=0x{identity.ControlOutPipe:X2}/IN=0x{identity.ControlInPipe:X2}]"))} y MaxPacketSize=64...");
                    WirelessHidDetectionService.ScanSupportedReceiverCollections(LogInput);
                }

                SetWaitingForControllerStatus();

                var probe = new WirelessWinUsbAggressiveSessionProbe(
                    LogInput,
                    UsbLock,
                    new WirelessWinUsbAggressiveSessionProbeOptions
                    {
                        // Two heartbeats ~0.5 s apart, on top of the first heartbeat and the runtime
                        // get/set validation.
                        FirstHeartbeatWindowMs = 1000,
                        // The session is already validated by replay, heartbeat, runtime get/set and the
                        // initial heartbeat window. An extra stability wait only delays the user: the
                        // background heartbeat controller keeps watching and raises SessionLost (its first
                        // failure verdict needs several missed heartbeats, well after we subscribe).
                        StableSessionTargetMs = 0,
                        AckWaitTimeoutMs = 2500,
                        AckReadTimeoutMs = 90,
                        ReplayDelayCapMs = 0,
                        ReplayReportLimit = null,
                        RequireRuntimeSetValidation = true,
                        EnableFileLogging = false,
                        EnableProtocolTrace = false,
                        ShouldHandshake = _wirelessLinkGate.ShouldHandshake,
                        RadioInputFrameObserver = (frame, length) =>
                        {
                            BeginWirelessHandshakeStatus();
                            ProcessWirelessWinUsbInputFrame(frame, length);
                        },
                        ControllerActivityObserver = () =>
                        {
                            BeginWirelessHandshakeStatus();
                        }
                    });
                var result = await probe.RunAsync(ct);
                if (!result.WirelessWinUsbAggressiveSessionStable ||
                    result.Transport == null ||
                    result.SessionController == null)
                {
                    _controllerNotLinked = result.ControllerNotLinked;
                    _controllerSilentOnReceiver = result.HandshakeFailure == WirelessHandshakeFailure.ControllerSilent;
                    if (!canceledForWiredUsb)
                    {
                        SetWaitingForControllerStatus();
                    }
                    LogInput($"[WIRELESS-WINUSB] Fallo probe aggressive stage={result.FailureStage ?? "unknown"} error={result.Error ?? "unknown"} log={result.LogPath}");
                    return false;
                }

                _wirelessWinUsbTransport = result.Transport;
                _wirelessWinUsbTransport.FrameObserver += ProcessWirelessWinUsbInputFrame;
                _wirelessWinUsbAuxRadioTransport = result.AuxiliaryRadioTransport;
                _wirelessWinUsbAuxRadioCts = result.AuxiliaryRadioPumpCts;
                _wirelessWinUsbAuxRadioTask = result.AuxiliaryRadioPumpTask;
                StartWirelessAuxRadioPumpMonitor(_wirelessWinUsbAuxRadioTask, _wirelessWinUsbAuxRadioCts);
                _wirelessSessionController = result.SessionController;
                _wirelessSessionController.SessionLost += HandleWirelessSessionLost;
                _transport = _wirelessWinUsbTransport;
                _ackReader = new ScufAckReader(_transport);
                _modeController = new DeviceModeController(UsbLock, _ackReader, _transport, LogInput, ScufProtocolProfile.Wireless);
                CurrentOperatingState = "WirelessWinUsbAggressiveSession";

                StartWirelessWiredUsbMonitor();
                StartWirelessForegroundMonitor();

                try
                {
                    LogInput("[VIGEM] Inicializando ViGEm en modo wireless WinUSB...");
                    _client = new ViGEmClient();
                    _xbox = _client.CreateXbox360Controller();
                    _xbox.AutoSubmitReport = false;
                    _xbox.Connect();
                    if (_xbox != null)
                    {
                        _xbox.FeedbackReceived += Xbox_FeedbackReceived;
                    }
                    IsViGEmActive = true;
                }
                catch (Exception ex)
                {
                    IsViGEmActive = false;
                    _xbox = null;
                    try { _client?.Dispose(); } catch { }
                    _client = null;
                    LogInput($"[VIGEM] WARN wireless WinUSB: {ex.Message}. Keeping WinUSB control/configuration and keyboard/mouse mappings.");
                }

                IsConnected = true;
                IsConnecting = false;
                _controllerSilentOnReceiver = false;
                _controllerNotLinked = false;
                ConnectionKind = ScufConnectionKind.Wireless;
                TransportName = "Wireless WinUSB";
                SetConnectionStatus(
                    ConnectionStatusState.WirelessConnected,
                    LocalizationService.Get("StatusControllerConnected"),
                        LocalizationService.Get("StatusControllerActive"));
                PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(ConnectionMode)));
                LogInput("[WIRELESS-WINUSB] Cambio de estado: IsConnected=true ConnectionMode=Wireless WinUSB");

                StartControllerSession(_wirelessSessionCts?.Token ?? CancellationToken.None);

                return true;
            }
            catch (OperationCanceledException)
            {
                SetConnectionStatus(
                    ConnectionStatusState.ReceiverOnly,
                    LocalizationService.Get("StatusWaitingController"),
                    LocalizationService.Get("StatusConnectControllerHint"));
                LogInput("[WIRELESS-WINUSB] Conexion cancelada/timeout.");
                return false;
            }
            catch (Exception ex)
            {
                SetConnectionStatus(
                    ConnectionStatusState.ReceiverOnly,
                    LocalizationService.Get("StatusWaitingController"),
                    LocalizationService.Get("StatusWirelessSessionFailed"));
                LogInput($"[WIRELESS-WINUSB] Conexion fallida: {ex.Message}");
                return false;
            }
            finally
            {
                try { wiredUsbMonitorCts.Cancel(); } catch { }
                try { await wiredUsbMonitorTask.WaitAsync(TimeSpan.FromMilliseconds(250)); } catch { }
                if (!IsConnected)
                {
                    IsConnecting = false;
                    await CleanupWirelessAsync();
                }
            }
        }

        private void HandleWirelessSessionLost()
        {
            LogInput("[WIRELESS] Sesion perdida detectada; liberando conexion activa.");
            _ = Task.Run(() =>
            {
                try
                {
                    Disconnect();
                }
                catch (Exception ex)
                {
                    LogInput($"[WIRELESS] Error al liberar conexion perdida: {ex.Message}");
                }
            });
        }

        private void StartWirelessForegroundMonitor()
        {
            StopWirelessForegroundMonitor();
            _wirelessForegroundMonitorCts = CancellationTokenSource.CreateLinkedTokenSource(_wirelessSessionCts?.Token ?? CancellationToken.None);
            var ct = _wirelessForegroundMonitorCts.Token;
            _wirelessForegroundMonitorTask = Task.Run(async () =>
            {
                try
                {
                    while (!ct.IsCancellationRequested)
                    {
                        await Task.Delay(1000, ct);
                        if (!IsConnected || ConnectionKind != ScufConnectionKind.Wireless)
                        {
                            continue;
                        }

                        var foregroundPath = ForegroundApplicationService.GetForegroundProcessPath();
                        if (string.IsNullOrWhiteSpace(foregroundPath) ||
                            string.Equals(foregroundPath, _lastWirelessForegroundPath, StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        _lastWirelessForegroundPath = foregroundPath;
                        LogInput($"[FOREGROUND] {foregroundPath}");
                    }
                }
                catch (OperationCanceledException)
                {
                    // Normal cleanup.
                }
                catch (Exception ex)
                {
                    LogInput($"[FOREGROUND] monitor stopped: {ex.Message}");
                }
            }, CancellationToken.None);
        }

        private void StopWirelessForegroundMonitor()
        {
            _wirelessForegroundMonitorCts?.Cancel();
            if (_wirelessForegroundMonitorTask != null)
            {
                try { _wirelessForegroundMonitorTask.Wait(500); } catch { }
            }

            _wirelessForegroundMonitorTask = null;
            _wirelessForegroundMonitorCts?.Dispose();
            _wirelessForegroundMonitorCts = null;
            _lastWirelessForegroundPath = string.Empty;
        }

        private void StartWirelessAuxRadioPumpMonitor(Task? pumpTask, CancellationTokenSource? pumpCts)
        {
            if (pumpTask == null || pumpCts == null)
            {
                return;
            }

            _ = Task.Run(async () =>
            {
                try
                {
                    await pumpTask;
                }
                catch (Exception ex)
                {
                    LogInput($"[WIRELESS-WINUSB] Auxiliary MI03 radio pump task ended with error: {ex.Message}");
                }

                if (pumpCts.IsCancellationRequested ||
                    !ReferenceEquals(_wirelessWinUsbAuxRadioTask, pumpTask) ||
                    !IsConnected ||
                    ConnectionKind != ScufConnectionKind.Wireless)
                {
                    return;
                }

                LogInput("[WIRELESS-WINUSB] Auxiliary MI03 radio pump ended unexpectedly during active session; treating wireless session as lost.");
                HandleWirelessSessionLost();
            });
        }

        private void StartWirelessWiredUsbMonitor()
        {
            StopWirelessWiredUsbMonitor();
            _wirelessWiredUsbMonitorCts = CancellationTokenSource.CreateLinkedTokenSource(_wirelessSessionCts?.Token ?? CancellationToken.None);
            var ct = _wirelessWiredUsbMonitorCts.Token;
            _wirelessWiredUsbMonitorTask = Task.Run(async () =>
            {
                try
                {
                    while (!ct.IsCancellationRequested)
                    {
                        await Task.Delay(300, ct);
                        if (!IsConnected || ConnectionKind != ScufConnectionKind.Wireless)
                        {
                            continue;
                        }

                        if (!IsWiredUsbDevicePresent())
                        {
                            continue;
                        }

                        LogInput("[WIRELESS] USB cableado detectado durante sesion wireless; liberando wireless para priorizar USB.");
                        Disconnect();
                        break;
                    }
                }
                catch (OperationCanceledException)
                {
                    // Normal cleanup.
                }
                catch (Exception ex)
                {
                    LogInput($"[WIRELESS] WARN monitor USB cableado fallido: {ex.Message}");
                }
            }, CancellationToken.None);
        }

        private void StopWirelessWiredUsbMonitor()
        {
            _wirelessWiredUsbMonitorCts?.Cancel();
            if (_wirelessWiredUsbMonitorTask != null && Task.CurrentId != _wirelessWiredUsbMonitorTask.Id)
            {
                try { _wirelessWiredUsbMonitorTask.Wait(500); } catch { }
            }

            _wirelessWiredUsbMonitorTask = null;
            _wirelessWiredUsbMonitorCts?.Dispose();
            _wirelessWiredUsbMonitorCts = null;
        }

        private async Task CleanupWirelessAsync()
        {
            ResetWirelessRuntimeInputState();
            StopWirelessWiredUsbMonitor();
            StopWirelessForegroundMonitor();

            if (_wirelessSessionController != null)
            {
                _wirelessSessionController.SessionLost -= HandleWirelessSessionLost;
                try { await _wirelessSessionController.StopHeartbeatAsync(); } catch { }
                _wirelessSessionController = null;
            }

            if (_wirelessWinUsbTransport != null)
            {
                try { await _wirelessWinUsbTransport.DisconnectAsync(); } catch { }
                _wirelessWinUsbTransport = null;
            }

            if (_wirelessWinUsbAuxRadioCts != null)
            {
                LogInput("[WIRELESS-WINUSB] Stopping auxiliary MI03 radio pump.");
                try { _wirelessWinUsbAuxRadioCts.Cancel(); } catch { }
            }

            if (_wirelessWinUsbAuxRadioTask != null)
            {
                try
                {
                    await _wirelessWinUsbAuxRadioTask.WaitAsync(TimeSpan.FromMilliseconds(500));
                    LogInput("[WIRELESS-WINUSB] Auxiliary MI03 radio pump stopped.");
                }
                catch (TimeoutException)
                {
                    LogInput("[WIRELESS-WINUSB] Auxiliary MI03 radio pump did not stop within cleanup timeout.");
                }
                catch (Exception ex)
                {
                    LogInput($"[WIRELESS-WINUSB] Auxiliary MI03 radio pump cleanup error: {ex.Message}");
                }

                _wirelessWinUsbAuxRadioTask = null;
            }

            if (_wirelessWinUsbAuxRadioCts != null)
            {
                try { _wirelessWinUsbAuxRadioCts.Dispose(); } catch { }
                _wirelessWinUsbAuxRadioCts = null;
            }

            if (_wirelessWinUsbAuxRadioTransport != null)
            {
                try { await _wirelessWinUsbAuxRadioTransport.DisconnectAsync(); } catch { }
                _wirelessWinUsbAuxRadioTransport = null;
            }

            _wirelessSessionCts?.Cancel();
            _wirelessSessionCts?.Dispose();
            _wirelessSessionCts = null;
        }
    }
}
