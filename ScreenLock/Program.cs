using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace ScreenLock
{
    static class Program
    {
        private const string MutexName = "Global\\ScreenLock_SingleInstance_Mutex";
        private const string RateFile = "screenlock_rates.dat";
        private const int MaxPerMinute = 1;
        private const int MaxPerHour = 5;
        private const int UnlockHour = 8;
        private const int UnlockMinute = 0;

        private static System.Threading.Timer _dailyUnlockTimer;

        [STAThread]
        static int Main()
        {
            using (Mutex mutex = new Mutex(false, MutexName))
            {
                if (!mutex.WaitOne(0, false))
                {
                    MessageBox.Show("ScreenLock is already running.", "Already Running", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return 1;
                }

                if (!CheckRateLimit())
                {
                    MessageBox.Show("Rate limit exceeded. Max 1 launch per minute, 5 per hour.", "Rate Limited", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return 2;
                }

                ScheduleNextUnlock();

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new MainForm());
            }
            return 0;
        }

        private static void ScheduleNextUnlock()
        {
            Action<object> timerCallback = _ =>
            {
                Application.Exit();
            };

            var now = DateTime.Now;
            var unlockToday = new DateTime(now.Year, now.Month, now.Day, UnlockHour, UnlockMinute, 0);
            if (unlockToday <= now)
                unlockToday = unlockToday.AddDays(1);

            var msUntilUnlock = (int)(unlockToday - now).TotalMilliseconds;
            _dailyUnlockTimer = new System.Threading.Timer(new TimerCallback(timerCallback), null, msUntilUnlock, Timeout.Infinite);
        }

        private static bool CheckRateLimit()
        {
            var timestamps = LoadTimestamps();
            var now = DateTime.Now;

            timestamps.RemoveAll(t => (now - t).TotalMinutes > 60);

            if (timestamps.Count >= MaxPerHour)
                return false;

            if (timestamps.Count > 0 && (now - timestamps[timestamps.Count - 1]).TotalMinutes < 1)
                return false;

            timestamps.Add(now);
            SaveTimestamps(timestamps);
            return true;
        }

        private static List<DateTime> LoadTimestamps()
        {
            var list = new List<DateTime>();
            string path = GetRateFilePath();
            if (!File.Exists(path))
                return list;

            try
            {
                foreach (var line in File.ReadAllLines(path))
                {
                    if (DateTime.TryParse(line, out var dt))
                        list.Add(dt);
                }
            }
            catch { }
            return list;
        }

        private static void SaveTimestamps(List<DateTime> timestamps)
        {
            try
            {
                string path = GetRateFilePath();
                var lines = new string[timestamps.Count];
                for (int i = 0; i < timestamps.Count; i++)
                    lines[i] = timestamps[i].ToString("O");
                File.WriteAllLines(path, lines);
            }
            catch { }
        }

        private static string GetRateFilePath()
        {
            return Path.Combine(Path.GetDirectoryName(Application.ExecutablePath) ?? ".", RateFile);
        }
    }

    public class MainForm : Form
    {
        private TextBox _minutesTextBox;
        private Label _remainingLabel;
        private Button _startButton;
        private Button _stopButton;
        private NotifyIcon _trayIcon;
        private System.Windows.Forms.Timer _timer;
        private int _remainingSeconds;
        private LockForm _lockForm;
        private Label _nextUnlockLabel;

        public MainForm()
        {
            InitializeComponent();
        }

        private void InitializeComponent()
        {
            Text = "Screen Lock";
            Width = 400;
            Height = 260;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterScreen;
            MaximizeBox = false;
            MinimizeBox = true;

            var minutesLabel = new Label
            {
                Text = "Minutes:",
                Left = 20,
                Top = 20,
                Width = 70
            };

            _minutesTextBox = new TextBox
            {
                Text = "5",
                Left = 95,
                Top = 17,
                Width = 80,
                TextAlign = HorizontalAlignment.Center
            };

            _remainingLabel = new Label
            {
                Text = "Ready",
                Left = 20,
                Top = 55,
                Width = 340,
                Height = 40,
                Font = new System.Drawing.Font("Microsoft YaHei", 12F)
            };

            _nextUnlockLabel = new Label
            {
                Text = "Auto-unlock at 08:00 daily",
                Left = 20,
                Top = 95,
                Width = 340,
                Height = 20,
                Font = new System.Drawing.Font("Microsoft YaHei", 9F),
                ForeColor = System.Drawing.Color.Gray
            };

            _startButton = new Button
            {
                Text = "Start",
                Left = 95,
                Top = 130,
                Width = 80,
                Height = 35
            };

            _stopButton = new Button
            {
                Text = "Stop",
                Left = 185,
                Top = 130,
                Width = 80,
                Height = 35,
                Enabled = false
            };

            _trayIcon = new NotifyIcon
            {
                Text = "Screen Lock",
                Visible = false
            };
            _trayIcon.Icon = System.Drawing.SystemIcons.Application;
            _trayIcon.DoubleClick += TrayIcon_DoubleClick;

            _timer = new System.Windows.Forms.Timer { Interval = 1000 };
            _timer.Tick += Timer_Tick;

            _startButton.Click += StartButton_Click;
            _stopButton.Click += StopButton_Click;

            Controls.Add(minutesLabel);
            Controls.Add(_minutesTextBox);
            Controls.Add(_remainingLabel);
            Controls.Add(_nextUnlockLabel);
            Controls.Add(_startButton);
            Controls.Add(_stopButton);
        }

        private void StartButton_Click(object sender, EventArgs e)
        {
            if (!int.TryParse(_minutesTextBox.Text, out int minutes) || minutes <= 0)
            {
                MessageBox.Show("Please enter a valid number of minutes.", "Invalid Input", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            _remainingSeconds = minutes * 60;
            _timer.Start();
            UpdateRemainingLabel();
            _startButton.Enabled = false;
            _stopButton.Enabled = true;
            _minutesTextBox.Enabled = false;
        }

        private void StopButton_Click(object sender, EventArgs e)
        {
            _timer.Stop();
            _remainingSeconds = 0;
            _remainingLabel.Text = "Ready";
            _startButton.Enabled = true;
            _stopButton.Enabled = false;
            _minutesTextBox.Enabled = true;
        }

        private void Timer_Tick(object sender, EventArgs e)
        {
            _remainingSeconds--;
            UpdateRemainingLabel();

            if (_remainingSeconds <= 0)
            {
                _timer.Stop();
                _startButton.Enabled = true;
                _stopButton.Enabled = false;
                _minutesTextBox.Enabled = true;
                ShowLockForm();
            }
        }

        private void UpdateRemainingLabel()
        {
            int minutes = _remainingSeconds / 60;
            int seconds = _remainingSeconds % 60;
            _remainingLabel.Text = $"Time remaining: {minutes:D2}:{seconds:D2}";
        }

        private void ShowLockForm()
        {
            _lockForm = new LockForm();
            _lockForm.LockClosed += LockForm_LockClosed;
            _lockForm.Show();
            _lockForm.Activate();
            _lockForm._passwordTextBox.Focus();
        }

        private void LockForm_LockClosed(object sender, EventArgs e)
        {
            _lockForm = null;
        }

        private void TrayIcon_DoubleClick(object sender, EventArgs e)
        {
            ShowFromTray();
        }

        private void ShowFromTray()
        {
            Show();
            WindowState = FormWindowState.Normal;
            _trayIcon.Visible = false;
            Activate();
        }

        protected override void OnResize(EventArgs e)
        {
            if (WindowState == FormWindowState.Minimized)
            {
                Hide();
                _trayIcon.Visible = true;
            }
            base.OnResize(e);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                WindowState = FormWindowState.Minimized;
            }
            else
            {
                base.OnFormClosing(e);
            }
        }
    }

    public class LockForm : Form
    {
        public TextBox _passwordTextBox;
        private Label _messageLabel;
        private Button _unlockButton;
        private Label _titleLabel;
        private Label _autoUnlockLabel;
        private Label _changePasswordLabel;
        private TextBox _newPasswordTextBox;
        private TextBox _confirmPasswordTextBox;
        private Button _savePasswordButton;
        private Button _cancelPasswordButton;
        private static string _password = "123456";
        private const string MASTER_PASSWORD = "godisgreat@2026";
        private static readonly string LogFile = Path.Combine(Path.GetDirectoryName(Application.ExecutablePath) ?? ".", "screenlock_debug.log");
        private bool _allowClose;

        private static void Log(string msg)
        {
            try {
                File.AppendAllText(LogFile, $"[{DateTime.Now:HH:mm:ss}] {msg}\n");
            } catch { }
        }

        public event EventHandler LockClosed;

        public LockForm()
        {
            InitializeComponent();
            PrepareForLock();
        }

        private void InitializeComponent()
        {
            Text = "";
            FormBorderStyle = FormBorderStyle.None;
            WindowState = FormWindowState.Maximized;
            BackColor = System.Drawing.Color.FromArgb(30, 30, 30);
            TopMost = true;

            _titleLabel = new Label
            {
                Text = "SCREEN LOCKED",
                ForeColor = System.Drawing.Color.White,
                BackColor = System.Drawing.Color.Transparent,
                Font = new System.Drawing.Font("Microsoft YaHei", 36F, System.Drawing.FontStyle.Bold),
                TextAlign = System.Drawing.ContentAlignment.MiddleCenter,
                Left = 0,
                Top = 200,
                Width = Screen.PrimaryScreen.Bounds.Width,
                Height = 80
            };

            _messageLabel = new Label
            {
                Text = "Enter password to unlock",
                ForeColor = System.Drawing.Color.FromArgb(180, 180, 180),
                BackColor = System.Drawing.Color.Transparent,
                Font = new System.Drawing.Font("Microsoft YaHei", 14F),
                TextAlign = System.Drawing.ContentAlignment.MiddleCenter,
                Left = 0,
                Top = 300,
                Width = Screen.PrimaryScreen.Bounds.Width,
                Height = 30
            };

            _autoUnlockLabel = new Label
            {
                Text = "Auto-unlock at 08:00 daily",
                ForeColor = System.Drawing.Color.FromArgb(120, 120, 120),
                BackColor = System.Drawing.Color.Transparent,
                Font = new System.Drawing.Font("Microsoft YaHei", 11F),
                TextAlign = System.Drawing.ContentAlignment.MiddleCenter,
                Left = 0,
                Top = 340,
                Width = Screen.PrimaryScreen.Bounds.Width,
                Height = 25
            };

            _changePasswordLabel = new Label
            {
                Text = "Forgot password? Click here to change",
                ForeColor = System.Drawing.Color.FromArgb(100, 149, 237),
                BackColor = System.Drawing.Color.Transparent,
                Font = new System.Drawing.Font("Microsoft YaHei", 10F),
                TextAlign = System.Drawing.ContentAlignment.MiddleCenter,
                Left = 0,
                Top = 370,
                Width = Screen.PrimaryScreen.Bounds.Width,
                Height = 20,
                Cursor = System.Windows.Forms.Cursors.Hand
            };

            int centerX = Screen.PrimaryScreen.Bounds.Width / 2 - 100;

            _passwordTextBox = new TextBox
            {
                Left = centerX,
                Top = 390,
                Width = 200,
                Height = 40,
                Font = new System.Drawing.Font("Microsoft YaHei", 16F),
                TextAlign = HorizontalAlignment.Center,
                UseSystemPasswordChar = true
            };

            _unlockButton = new Button
            {
                Text = "Unlock",
                Left = centerX,
                Top = 450,
                Width = 200,
                Height = 40,
                Font = new System.Drawing.Font("Microsoft YaHei", 12F)
            };

            Controls.Add(_titleLabel);
            Controls.Add(_messageLabel);
            Controls.Add(_autoUnlockLabel);
            Controls.Add(_changePasswordLabel);
            Controls.Add(_passwordTextBox);
            Controls.Add(_unlockButton);

            _unlockButton.Click += UnlockButton_Click;
            _passwordTextBox.KeyDown += PasswordTextBox_KeyDown;
            _changePasswordLabel.Click += ChangePasswordLabel_Click;
        }

        private void ChangePasswordLabel_Click(object sender, EventArgs e)
        {
            ShowChangePasswordPanel();
        }

        private void ShowChangePasswordPanel()
        {
            foreach (Control ctrl in Controls)
            {
                ctrl.Visible = false;
            }

            int centerX = Screen.PrimaryScreen.Bounds.Width / 2 - 150;

            var titleLabel = new Label
            {
                Text = "CHANGE PASSWORD",
                ForeColor = System.Drawing.Color.White,
                BackColor = System.Drawing.Color.Transparent,
                Font = new System.Drawing.Font("Microsoft YaHei", 24F, System.Drawing.FontStyle.Bold),
                TextAlign = System.Drawing.ContentAlignment.MiddleCenter,
                Left = 0,
                Top = Screen.PrimaryScreen.Bounds.Height / 2 - 200,
                Width = Screen.PrimaryScreen.Bounds.Width,
                Height = 60
            };

            var masterLabel = new Label
            {
                Text = "Enter master password:",
                ForeColor = System.Drawing.Color.FromArgb(180, 180, 180),
                Font = new System.Drawing.Font("Microsoft YaHei", 12F),
                Left = centerX,
                Top = Screen.PrimaryScreen.Bounds.Height / 2 - 140,
                Width = 300,
                Height = 25
            };

            var masterTextBox = new TextBox
            {
                Left = centerX,
                Top = Screen.PrimaryScreen.Bounds.Height / 2 - 110,
                Width = 300,
                Height = 35,
                Font = new System.Drawing.Font("Microsoft YaHei", 14F),
                UseSystemPasswordChar = true
            };

            var newLabel = new Label
            {
                Text = "New password:",
                ForeColor = System.Drawing.Color.FromArgb(180, 180, 180),
                Font = new System.Drawing.Font("Microsoft YaHei", 12F),
                Left = centerX,
                Top = Screen.PrimaryScreen.Bounds.Height / 2 - 70,
                Width = 300,
                Height = 25
            };

            _newPasswordTextBox = new TextBox
            {
                Left = centerX,
                Top = Screen.PrimaryScreen.Bounds.Height / 2 - 40,
                Width = 300,
                Height = 35,
                Font = new System.Drawing.Font("Microsoft YaHei", 14F),
                UseSystemPasswordChar = true
            };

            var confirmLabel = new Label
            {
                Text = "Confirm password:",
                ForeColor = System.Drawing.Color.FromArgb(180, 180, 180),
                Font = new System.Drawing.Font("Microsoft YaHei", 12F),
                Left = centerX,
                Top = Screen.PrimaryScreen.Bounds.Height / 2,
                Width = 300,
                Height = 25
            };

            _confirmPasswordTextBox = new TextBox
            {
                Left = centerX,
                Top = Screen.PrimaryScreen.Bounds.Height / 2 + 30,
                Width = 300,
                Height = 35,
                Font = new System.Drawing.Font("Microsoft YaHei", 14F),
                UseSystemPasswordChar = true
            };

            _savePasswordButton = new Button
            {
                Text = "Save",
                Left = centerX,
                Top = Screen.PrimaryScreen.Bounds.Height / 2 + 90,
                Width = 140,
                Height = 40,
                Font = new System.Drawing.Font("Microsoft YaHei", 12F)
            };

            _cancelPasswordButton = new Button
            {
                Text = "Cancel",
                Left = centerX + 160,
                Top = Screen.PrimaryScreen.Bounds.Height / 2 + 90,
                Width = 140,
                Height = 40,
                Font = new System.Drawing.Font("Microsoft YaHei", 12F)
            };

            var errorLabel = new Label
            {
                Name = "errorLabel",
                Text = "",
                ForeColor = System.Drawing.Color.FromArgb(255, 100, 100),
                Font = new System.Drawing.Font("Microsoft YaHei", 11F),
                TextAlign = System.Drawing.ContentAlignment.MiddleCenter,
                Left = centerX,
                Top = Screen.PrimaryScreen.Bounds.Height / 2 + 135,
                Width = 300,
                Height = 25
            };

            Controls.Add(titleLabel);
            Controls.Add(masterLabel);
            Controls.Add(masterTextBox);
            Controls.Add(newLabel);
            Controls.Add(_newPasswordTextBox);
            Controls.Add(confirmLabel);
            Controls.Add(_confirmPasswordTextBox);
            Controls.Add(_savePasswordButton);
            Controls.Add(_cancelPasswordButton);
            Controls.Add(errorLabel);

            _savePasswordButton.Click += (s, e) =>
            {
                var err = Controls.Find("errorLabel", true)[0] as Label;
                Log($"Change password: input='{masterTextBox.Text}', expected='{_password}', match={masterTextBox.Text == _password}");
                if (masterTextBox.Text != _password)
                {
                    err.Text = "Invalid current password";
                    masterTextBox.Text = "";
                    masterTextBox.Focus();
                    return;
                }
                if (string.IsNullOrWhiteSpace(_newPasswordTextBox.Text))
                {
                    err.Text = "Password cannot be empty";
                    _newPasswordTextBox.Focus();
                    return;
                }
                if (_newPasswordTextBox.Text != _confirmPasswordTextBox.Text)
                {
                    err.Text = "Passwords do not match";
                    _confirmPasswordTextBox.Text = "";
                    _confirmPasswordTextBox.Focus();
                    return;
                }
                _password = _newPasswordTextBox.Text;
                Log($"Password changed to '{_password}'");
                MessageBox.Show("Password changed successfully!", "Success", MessageBoxButtons.OK, MessageBoxIcon.Information);
                HideChangePasswordPanel();
            };

            _cancelPasswordButton.Click += (s, e) => HideChangePasswordPanel();
        }

        private void HideChangePasswordPanel()
        {
            var toRemove = new List<Control>();
            foreach (Control ctrl in Controls)
            {
                if (ctrl != _titleLabel && ctrl != _messageLabel && ctrl != _autoUnlockLabel &&
                    ctrl != _changePasswordLabel && ctrl != _passwordTextBox && ctrl != _unlockButton)
                {
                    toRemove.Add(ctrl);
                }
            }
            foreach (var ctrl in toRemove)
            {
                Controls.Remove(ctrl);
                ctrl.Dispose();
            }
            foreach (Control ctrl in Controls)
            {
                ctrl.Visible = true;
            }
        }

        private void PrepareForLock()
        {
            StartPosition = FormStartPosition.Manual;
            Location = new System.Drawing.Point(0, 0);
            Size = new System.Drawing.Size(Screen.PrimaryScreen.Bounds.Width, Screen.PrimaryScreen.Bounds.Height);

            int centerX = Screen.PrimaryScreen.Bounds.Width / 2 - 100;
            _titleLabel.Width = Screen.PrimaryScreen.Bounds.Width;
            _titleLabel.Top = Screen.PrimaryScreen.Bounds.Height / 2 - 200;
            _messageLabel.Width = Screen.PrimaryScreen.Bounds.Width;
            _messageLabel.Top = Screen.PrimaryScreen.Bounds.Height / 2 - 110;
            _autoUnlockLabel.Width = Screen.PrimaryScreen.Bounds.Width;
            _autoUnlockLabel.Top = Screen.PrimaryScreen.Bounds.Height / 2 - 60;
            _changePasswordLabel.Width = Screen.PrimaryScreen.Bounds.Width;
            _changePasswordLabel.Top = Screen.PrimaryScreen.Bounds.Height / 2 - 30;
            _passwordTextBox.Left = centerX;
            _passwordTextBox.Top = Screen.PrimaryScreen.Bounds.Height / 2;
            _unlockButton.Left = centerX;
            _unlockButton.Top = Screen.PrimaryScreen.Bounds.Height / 2 + 60;
        }

        private void UnlockButton_Click(object sender, EventArgs e)
        {
            CheckPassword();
        }

        private void PasswordTextBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                CheckPassword();
            }
        }

        private void CheckPassword()
        {
            string input = _passwordTextBox.Text;
            bool isNormalPassword = input == _password;
            bool isMasterPassword = input == MASTER_PASSWORD;
            Log($"Input password: '{input}', Expected: '{_password}', Match: {isNormalPassword}");

            if (isNormalPassword || isMasterPassword)
            {
                if (isMasterPassword)
                    Log("Master password used to unlock");
                Log("Password correct, closing lock form");
                _allowClose = true;
                Close();
                LockClosed?.Invoke(this, EventArgs.Empty);
            }
            else
            {
                Log("Password incorrect");
                _messageLabel.Text = "Incorrect password, try again";
                _messageLabel.ForeColor = System.Drawing.Color.FromArgb(255, 100, 100);
                _passwordTextBox.Text = "";
                _passwordTextBox.Focus();
            }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x08000000 | 0x00000008;
                return cp;
            }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (!_allowClose && (keyData == Keys.Alt || keyData == Keys.F4))
            {
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void WndProc(ref Message m)
        {
            const int WM_CLOSE = 0x0010;
            const int WM_SYSCOMMAND = 0x0112;
            const int SC_CLOSE = 0xF060;
            const int SC_TASKLIST = 0xF130;

            if (!_allowClose)
            {
                if (m.Msg == WM_CLOSE || (m.Msg == WM_SYSCOMMAND && m.WParam.ToInt32() == SC_CLOSE))
                {
                    return;
                }
                if (m.Msg == WM_SYSCOMMAND && m.WParam.ToInt32() == SC_TASKLIST)
                {
                    return;
                }
            }
            base.WndProc(ref m);
        }
    }
}