using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Text;
using System.Threading;

namespace MaxsunRgb
{
    /// <summary>
    /// One device-owning worker. UI changes replace a desired-state snapshot and
    /// wake the worker; device I/O is never performed on the UI thread or from a
    /// second background thread. Rapid changes are coalesced to the latest plan.
    /// </summary>
    public sealed class LightingRuntime : IDisposable
    {
        public const int AnimationIntervalMs = 50;
        public const int RefreshIntervalMs = 1000;
        public const int ReconnectIntervalMs = 1500;

        private readonly object _gate = new object();
        private readonly AutoResetEvent _wake = new AutoResetEvent(false);
        private readonly ManualResetEvent _stop = new ManualResetEvent(false);
        private readonly Func<ILedDevice> _controllerFactory;
        private Thread _thread;
        private LightingPlan _plan;
        private bool _wantConnected = true;
        private bool _forceReconnect;
        private bool _started;
        private bool _disposed;
        private bool _reportedConnected;
        private string _connectionMessage = "正在连接控制器…";

        public event Action<bool, string> ConnectionChanged;
        public event Action<string> Log;

        public LightingRuntime() : this(delegate { return new LedController(); }) { }

        public LightingRuntime(Func<ILedDevice> controllerFactory)
        {
            if (controllerFactory == null) throw new ArgumentNullException("controllerFactory");
            _controllerFactory = controllerFactory;
            _thread = new Thread(WorkerLoop);
            _thread.IsBackground = true;
            _thread.Name = "MaxsunRgb.Lighting";
        }

        /// <summary>Starts device I/O after the caller has subscribed to status and log events.</summary>
        public void Start()
        {
            lock (_gate)
            {
                if (_disposed || _started) return;
                _started = true;
            }
            _thread.Start();
        }

        public bool IsConnected
        {
            get { lock (_gate) return _reportedConnected; }
        }

        public string ConnectionMessage
        {
            get { lock (_gate) return _connectionMessage; }
        }

        public void SetPlan(LightingPlan plan)
        {
            if (plan == null) throw new ArgumentNullException("plan");
            LightingPlan snapshot = plan.Clone();
            snapshot.Normalize();
            lock (_gate)
            {
                if (_disposed) return;
                _plan = snapshot;
            }
            _wake.Set();
        }

        public void Connect()
        {
            lock (_gate)
            {
                if (_disposed) return;
                _wantConnected = true;
                _forceReconnect = true;
            }
            _wake.Set();
        }

        public void Disconnect()
        {
            lock (_gate)
            {
                if (_disposed) return;
                _wantConnected = false;
                _forceReconnect = false;
            }
            _wake.Set();
        }

        private bool WantsConnection(out bool force)
        {
            lock (_gate)
            {
                force = _forceReconnect;
                _forceReconnect = false;
                return _wantConnected;
            }
        }

        private bool CopyCurrentPlan(LightingPlan destination)
        {
            lock (_gate)
            {
                if (_plan == null) return false;
                _plan.CopyTo(destination);
                return true;
            }
        }

        private void ReportConnection(bool connected, string message)
        {
            bool changed;
            lock (_gate)
            {
                changed = _reportedConnected != connected || _connectionMessage != message;
                _reportedConnected = connected;
                _connectionMessage = message ?? String.Empty;
            }
            if (!changed) return;
            Action<bool, string> handler = ConnectionChanged;
            if (handler != null) { try { handler(connected, message ?? String.Empty); } catch { } }
        }

        private void RaiseLog(string message)
        {
            Action<string> handler = Log;
            if (handler != null) { try { handler(message); } catch { } }
        }

        private void WorkerLoop()
        {
            ILedDevice controller = null;
            bool lastApplyOk = true;
            long lastLoggedRevision = -1;
            long activeRevision = -1;
            DateTime activeStart = DateTime.UtcNow;
            DateTime due = DateTime.MinValue;
            DateTime nextConnectAttempt = DateTime.MinValue;
            string lastConnectError = null;
            bool everOpened = false;
            // Worker-owned reusable state. The UI still publishes immutable
            // snapshots; the worker copies the latest snapshot into these
            // objects and never allocates frames or lists on the 20 Hz path.
            LightingPlan targetPlan = new LightingPlan();
            LightingFrameBuffer frameBuffer = new LightingFrameBuffer();
            bool[] wanted = new bool[LedChannel.All.Length];
            List<LedFrame> send = new List<LedFrame>(LedChannel.All.Length);
            WaitHandle[] waitHandles = new WaitHandle[] { _stop, _wake };
            // Outputs whose state has been written since the last connection.
            // Unknown on open, so the first batch after connecting always writes
            // every output once; afterwards only active and newly disabled
            // outputs need traffic during animation.
            bool[] written = { true, true, true, true };

            try
            {
                while (true)
                {
                    DateTime now = DateTime.UtcNow;
                    bool hasPlan = CopyCurrentPlan(targetPlan);
                    bool forcePeek;
                    bool wantPeek;
                    lock (_gate)
                    {
                        wantPeek = _wantConnected;
                        forcePeek = _forceReconnect;
                    }
                    int timeout;
                    if (!wantPeek)
                    {
                        timeout = Timeout.Infinite;
                    }
                    else if (controller == null || !controller.Connected || forcePeek)
                    {
                        timeout = nextConnectAttempt <= now ? 0 : (int)Math.Min(1000, Math.Ceiling((nextConnectAttempt - now).TotalMilliseconds));
                    }
                    else if (!hasPlan)
                    {
                        timeout = 1000;
                    }
                    else
                    {
                        if (activeRevision != targetPlan.Revision)
                        {
                            activeRevision = targetPlan.Revision;
                            activeStart = now;
                            due = now;
                        }
                        timeout = due <= now ? 0 : (int)Math.Min(1000, Math.Ceiling((due - now).TotalMilliseconds));
                    }

                    int signal = WaitHandle.WaitAny(waitHandles, timeout);
                    if (signal == 0) break;
                    if (_disposed) break;
                    now = DateTime.UtcNow;

                    bool force;
                    bool want = WantsConnection(out force);
                    if (!want)
                    {
                        if (controller != null && controller.Connected)
                        {
                            controller.Disconnect();
                            RaiseLog("已断开控制器（后台保持待命）。");
                        }
                        ReportConnection(false, "已断开 · 点击连接");
                        lastConnectError = null;
                        activeRevision = -1;
                        lastLoggedRevision = -1;
                        continue;
                    }

                    if (controller == null)
                    {
                        controller = _controllerFactory();
                        controller.Log = delegate(string message) { RaiseLog(message); };
                    }

                    if (!controller.Connected || force)
                    {
                        if (force && controller.Connected)
                        {
                            controller.Disconnect();
                            nextConnectAttempt = now;
                        }
                        if (nextConnectAttempt <= now)
                        {
                            string error;
                            bool opened = controller.Connect(out error);
                            nextConnectAttempt = now.AddMilliseconds(opened ? ReconnectIntervalMs : ReconnectIntervalMs + 500);
                            if (opened)
                            {
                                string path = controller.DevicePath ?? "ENE 0x0CF2:0x7750";
                                ReportConnection(true, "设备已连接");
                                RaiseLog((everOpened ? "已重新连接 " : "已连接 ") + path);
                                everOpened = true;
                                lastConnectError = null;
                                lastApplyOk = true;
                                activeRevision = -1;
                                lastLoggedRevision = -1;
                                for (int i = 0; i < written.Length; i++) written[i] = true;
                                due = now;
                            }
                            else
                            {
                                ReportConnection(false, "未连接 · 自动重试中");
                                if (lastConnectError == null || lastConnectError != error)
                                {
                                    lastConnectError = error;
                                    RaiseLog("连接尚未就绪：" + error);
                                }
                            }
                        }
                    }

                    if (!controller.Connected) continue;

                    if (!CopyCurrentPlan(targetPlan)) continue;
                    LightingPlan plan = targetPlan;
                    if (activeRevision != plan.Revision)
                    {
                        activeRevision = plan.Revision;
                        activeStart = now;
                        due = now;
                        lastApplyOk = true;
                    }
                    if (now < due) continue;

                    double elapsed = (now - activeStart).TotalMilliseconds;
                    bool animated = plan.Effect == LightingEffect.Breathing || plan.Effect == LightingEffect.Rainbow;
                    try
                    {
                        frameBuffer.Render(plan, elapsed);
                    }
                    catch (Exception ex)
                    {
                        RaiseLog("渲染失败：" + ex.Message);
                        due = now.AddMilliseconds(RefreshIntervalMs);
                        continue;
                    }

                    if (plan.Effect == LightingEffect.LaneProbe)
                    {
                        Array.Clear(wanted, 0, wanted.Length);
                        wanted[plan.ProbeChannel] = true;
                    }
                    else
                    {
                        for (int i = 0; i < wanted.Length; i++) wanted[i] = plan.Selected[i];
                    }
                    IList<LedFrame> frames = frameBuffer.View;
                    send.Clear();
                    for (int i = 0; i < frames.Count; i++)
                    {
                        int index = frames[i].Channel.Index;
                        if (wanted[index] || written[index]) send.Add(frames[i]);
                    }

                    bool ok = true;
                    if (send.Count > 0)
                    {
                        try { ok = controller.WriteFrames(send); }
                        catch (Exception ex)
                        {
                            RaiseLog("写入异常：" + ex.Message);
                            ok = false;
                        }
                    }

                    if (ok)
                    {
                        if (lastLoggedRevision != plan.Revision)
                        {
                            lastLoggedRevision = plan.Revision;
                            RaiseLog(Describe(plan, frames));
                        }
                        else if (!lastApplyOk)
                        {
                            RaiseLog("控制器输出已恢复。");
                        }
                        lastApplyOk = true;
                        Array.Copy(wanted, written, wanted.Length);
                        // Record which outputs are now under explicit control.
                        // Newly disabled outputs were black in this batch; later
                        // animation ticks need only resend active outputs.
                        due = now.AddMilliseconds(animated ? AnimationIntervalMs : RefreshIntervalMs);
                    }
                    else
                    {
                        if (lastApplyOk || lastLoggedRevision != plan.Revision)
                        {
                            RaiseLog("本次输出未完整确认，正在重新连接控制器。");
                            lastLoggedRevision = plan.Revision;
                        }
                        lastApplyOk = false;
                        controller.Disconnect();
                        ReportConnection(false, "输出异常 · 正在重连");
                        nextConnectAttempt = now.AddMilliseconds(350);
                        activeRevision = -1;
                    }
                }
            }
            catch (Exception ex)
            {
                RaiseLog("灯光后台线程异常终止：" + ex.Message);
                ReportConnection(false, "后台线程异常");
            }
            finally
            {
                if (controller != null)
                {
                    try { controller.Dispose(); } catch { }
                }
            }
        }

        private static string Describe(LightingPlan plan, IList<LedFrame> frames)
        {
            StringBuilder sb = new StringBuilder();
            if (plan.Effect == LightingEffect.LaneProbe)
            {
                sb.Append("校色探针：").Append(frames[0].Channel.Name)
                  .Append(" · 物理字节 ").Append(plan.ProbeLane.ToString(CultureInfo.InvariantCulture));
                return sb.ToString();
            }
            sb.Append("已应用 ").Append(LightingSettings.EffectLabel(plan.Effect));
            if (plan.Effect != LightingEffect.Rainbow && plan.Effect != LightingEffect.Off)
            {
                Color c = plan.Color;
                sb.Append(" #").Append(c.R.ToString("X2")).Append(c.G.ToString("X2")).Append(c.B.ToString("X2"));
            }
            bool any = false;
            for (int i = 0; i < plan.Selected.Length; i++) if (plan.Selected[i]) any = true;
            if (!any)
            {
                sb.Append(" · 全部输出已关闭");
                return sb.ToString();
            }
            if (plan.Effect != LightingEffect.Off)
                sb.Append(" · 亮度 ").Append(FrameEncoder.ClampPercent(plan.Brightness).ToString(CultureInfo.InvariantCulture)).Append("%");
            sb.Append(" · ");
            bool first = true;
            for (int i = 0; i < frames.Count; i++)
            {
                if (!plan.Selected[frames[i].Channel.Index]) continue;
                if (!first) sb.Append("，");
                first = false;
                sb.Append(frames[i].Channel.Name).Append("[").Append(frames[i].Order).Append("]");
            }
            return sb.ToString();
        }

        public void Dispose()
        {
            Thread thread;
            lock (_gate)
            {
                if (_disposed) return;
                _disposed = true;
                thread = _thread;
            }
            _stop.Set();
            _wake.Set();
            if (_started && thread != null && thread != Thread.CurrentThread)
            {
                try { thread.Join(2500); } catch { }
            }
            _wake.Close();
            _stop.Close();
        }
    }
}
