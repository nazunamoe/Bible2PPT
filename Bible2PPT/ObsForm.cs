using System;
using System.Drawing;
using System.Net;
using System.Windows.Forms;
using Bible2PPT.Controls;
using Bible2PPT.Services.ObsService;

namespace Bible2PPT
{
    /// <summary>
    /// OBS에 등록할 주소를 안내하는 창. 창이 열려 있는 동안 자막 서버가 켜져 있다.
    /// </summary>
    internal class ObsForm : AssemblyIconForm
    {
        private readonly ObsOverlayServer _server;

        public ObsForm(ObsOverlayServer server)
        {
            _server = server;

            Text = "OBS 자막 - 성경2PPT";
            AutoScaleMode = AutoScaleMode.Font;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Padding = new Padding(12);

            var layout = new TableLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 2,
                Dock = DockStyle.Fill,
            };
            AddUrl(layout, "1. 조작 화면: OBS의 독 → 사용자 지정 브라우저 독에 추가", _server.DockUrl);
            AddUrl(layout, "2. 자막 화면: 장면에 브라우저 소스로 추가 (크기는 캔버스와 같게)", _server.OverlayUrl);
            AddLabel(layout, "방송하는 동안 이 창을 켜 두세요. 창을 닫으면 자막을 조작할 수 없습니다.");
            Controls.Add(layout);
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            try
            {
                _server.Start();
            }
            catch (HttpListenerException ex)
            {
                MessageBox.Show(
                    $"OBS 자막을 시작하지 못했습니다. OBS 자막 창이 이미 열려 있거나 다른 프로그램이 {_server.Port}번 포트를 사용 중일 수 있습니다.\n\n자세한 오류: {ex.Message}",
                    Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
                BeginInvoke(new Action(Close));
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _server.Stop();
            base.OnFormClosed(e);
        }

        private static void AddLabel(TableLayoutPanel layout, string text)
        {
            var label = new Label { AutoSize = true, Margin = new Padding(3, 10, 3, 3), Text = text };
            layout.Controls.Add(label);
            layout.SetColumnSpan(label, 2);
        }

        private static void AddUrl(TableLayoutPanel layout, string description, string url)
        {
            AddLabel(layout, description);
            layout.Controls.Add(new TextBox
            {
                Anchor = AnchorStyles.Left | AnchorStyles.Right,
                MinimumSize = new Size(320, 0),
                ReadOnly = true,
                Text = url,
            });
            var copyButton = new Button { AutoSize = true, Text = "복사" };
            copyButton.Click += (sender, e) => Clipboard.SetText(url);
            layout.Controls.Add(copyButton);
        }
    }
}
