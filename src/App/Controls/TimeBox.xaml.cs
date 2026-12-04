using System;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using SoundScreenScheduler.Services;

namespace SoundScreenScheduler.Controls
{
    /// <summary>HH:mm 时间输入框：可手输、方向键微调、上下按钮步进，非法输入自动回退。</summary>
    public partial class TimeBox : UserControl
    {
        static readonly Regex AllowedInput = new Regex(@"^[\d:]*$");

        int _hour;
        int _minute;

        public event EventHandler TimeChanged;

        public TimeBox()
        {
            InitializeComponent();

            Editor.PreviewTextInput += OnPreviewTextInput;
            Editor.LostFocus += (s, e) => Commit();
            Editor.PreviewKeyDown += OnPreviewKeyDown;
            Editor.GotKeyboardFocus += (s, e) => Editor.SelectAll();
            Editor.TextChanged += OnAutoFormat;
            IsKeyboardFocusWithinChanged += (s, e) => SetFocusVisual(IsKeyboardFocusWithin);

            UpButton.Click += (s, e) => Nudge(1);
            DownButton.Click += (s, e) => Nudge(-1);
        }

        public int Hour
        {
            get { return _hour; }
        }

        public int Minute
        {
            get { return _minute; }
        }

        /// <summary>已生效的时间；输入中但未提交的非法内容不会污染它。</summary>
        public string Value
        {
            get { return TimeUtil.Format(_hour, _minute); }
            set { Apply(value, false); }
        }

        /// <summary>写入前先把当前编辑内容结算掉，避免用户没离开焦点就点了保存。</summary>
        public string CommittedValue
        {
            get
            {
                Commit();
                return Value;
            }
        }

        void Apply(string hhmm, bool notify)
        {
            int h, m;
            if (!TimeUtil.TryParse(hhmm, out h, out m))
            {
                Editor.Text = Value;
                return;
            }

            bool changed = h != _hour || m != _minute;
            _hour = h;
            _minute = m;
            Editor.Text = TimeUtil.Format(h, m);
            if (changed && notify) { RaiseChanged(); }
        }

        void Commit()
        {
            Apply(Editor.Text, true);
        }

        void Nudge(int deltaMinutes)
        {
            Commit();
            int total = (_hour * 60 + _minute + deltaMinutes) % (24 * 60);
            if (total < 0) { total += 24 * 60; }
            Apply(TimeUtil.Format(total / 60, total % 60), true);
        }

        void OnPreviewTextInput(object sender, TextCompositionEventArgs e)
        {
            e.Handled = !AllowedInput.IsMatch(e.Text);
        }

        void OnAutoFormat(object sender, TextChangedEventArgs e)
        {
            string text = Editor.Text;
            if (text.Length == 4 && text.IndexOf(':') < 0)
            {
                Editor.Text = text.Substring(0, 2) + ":" + text.Substring(2, 2);
                Editor.CaretIndex = Editor.Text.Length;
            }
        }

        void OnPreviewKeyDown(object sender, KeyEventArgs e)
        {
            switch (e.Key)
            {
                case Key.Enter:
                    Commit();
                    Editor.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
                    e.Handled = true;
                    break;
                case Key.Escape:
                    Editor.Text = Value;
                    e.Handled = true;
                    break;
                case Key.Up:
                    Nudge(1);
                    e.Handled = true;
                    break;
                case Key.Down:
                    Nudge(-1);
                    e.Handled = true;
                    break;
            }
        }

        void SetFocusVisual(bool focused)
        {
            string key = focused ? "AccentBrush" : "InputBorderBrush";
            BoxBorder.BorderBrush = (System.Windows.Media.Brush)FindResource(key);
        }

        void RaiseChanged()
        {
            EventHandler handler = TimeChanged;
            if (handler != null) { handler(this, EventArgs.Empty); }
        }
    }
}
