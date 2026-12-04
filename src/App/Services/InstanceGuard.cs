using System;
using System.Threading;

namespace SoundScreenScheduler.Services
{
    /// <summary>
    /// 单实例守护：第二次启动把已有窗口唤到前台；同时接收外部发来的退出请求
    /// （安装程序卸载时用它优雅退出，避免托盘图标残留）。
    /// </summary>
    internal sealed class InstanceGuard : IDisposable
    {
        public const string ShowEventName = @"Local\SoundScreenScheduler.ShowWindow";
        public const string ExitEventName = @"Local\SoundScreenScheduler.ExitRequest";
        const string MutexName = @"Local\SoundScreenScheduler.SingleInstance";

        readonly Mutex _mutex;
        readonly EventWaitHandle _showEvent;
        readonly EventWaitHandle _exitEvent;
        readonly bool _isFirst;
        Thread _pump;
        volatile bool _listening;

        public event Action ShowRequested;
        public event Action ExitRequested;

        public bool IsFirstInstance
        {
            get { return _isFirst; }
        }

        public InstanceGuard()
        {
            bool createdNew;
            _mutex = new Mutex(false, MutexName, out createdNew);
            try
            {
                _isFirst = _mutex.WaitOne(0, false);
            }
            catch (AbandonedMutexException)
            {
                // 上一个实例异常退出留下的废弃互斥体，直接接管
                _isFirst = true;
            }

            if (_isFirst)
            {
                _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
                _exitEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ExitEventName);
            }
        }

        public void StartListening()
        {
            _listening = true;
            _pump = new Thread(Pump) { IsBackground = true };
            _pump.Start();
        }

        void Pump()
        {
            WaitHandle[] handles = { _showEvent, _exitEvent };
            while (_listening)
            {
                int index = WaitHandle.WaitAny(handles, 500);
                if (index == 0)
                {
                    Action handler = ShowRequested;
                    if (handler != null) { handler(); }
                }
                else if (index == 1)
                {
                    Action handler = ExitRequested;
                    if (handler != null) { handler(); }
                }
            }
        }

        /// <summary>给已在运行的实例发信号；没有实例在跑时返回 false。</summary>
        public static bool Signal(string eventName)
        {
            EventWaitHandle existing;
            if (!EventWaitHandle.TryOpenExisting(eventName, out existing)) { return false; }
            using (existing)
            {
                existing.Set();
            }
            return true;
        }

        public void Dispose()
        {
            _listening = false;
            if (_pump != null)
            {
                _pump.Join(1000);
                _pump = null;
            }
            if (_showEvent != null) { _showEvent.Dispose(); }
            if (_exitEvent != null) { _exitEvent.Dispose(); }
            if (_mutex != null)
            {
                if (_isFirst) { _mutex.ReleaseMutex(); }
                _mutex.Dispose();
            }
        }
    }
}
