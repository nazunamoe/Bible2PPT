using System;
using System.Diagnostics;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Bible2PPT.Services;
using Xunit;

namespace Bible2PPT.Tests.Services
{
    public class HiddenPowerPointTest
    {
        private const string PowerPointProcessName = @"POWERPNT";

        private bool IsPowerPointRunning()
            => Process.GetProcessesByName(PowerPointProcessName).Any();

        [Fact]
        public async void TestLifetime()
        {
            // 파워포인트를 잘 켜고 끄는지 확인하는 테스트이므로
            // 파워포인트가 이미 켜졌으면 테스트를 건너뜀
            if (IsPowerPointRunning())
            {
                return;
            }

            using (var powerpoint = new HiddenPowerPoint())
            {
                Assert.True(IsPowerPointRunning());
            }

            // COM 완전 정리를 위해 GC 작동
            GC.Collect();
            GC.WaitForPendingFinalizers();

            // 일부 환경에서 파워포인트가 바로 종료되지는 않으므로
            // 10번까지 3초마다 파워포인트가 끝났는지 확인
            foreach (var _ in Enumerable.Range(0, 10))
            {
                await Task.Delay(3000).ConfigureAwait(false);
                if (!IsPowerPointRunning())
                {
                    break;
                }
            }
            Assert.False(IsPowerPointRunning());
        }

        // MsoAutomationSecurity 값 (테스트 프로젝트는 Office 형식을 참조하지 않으므로 숫자로 비교)
        private const int AutomationSecurityLow = 1;
        private const int AutomationSecurityForceDisable = 3;

        private static dynamic GetApplication(HiddenPowerPoint powerpoint)
            => typeof(HiddenPowerPoint).GetProperty("Instance")!.GetValue(powerpoint)!;

        [Fact]
        public void TestDisablesMacrosAndRestoresUserSetting()
        {
            // 파워포인트를 직접 켜고 끄는 테스트이므로 파워포인트가 이미 켜졌으면 테스트를 건너뜀
            if (IsPowerPointRunning())
            {
                return;
            }

            var user = CheckMacroSecurityWithUserPowerPoint();

            // COM 참조를 모두 해제한 뒤에 기다려야 파워포인트가 끝남
            Assert.True(user.HasQuit);
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            GC.WaitForPendingFinalizers();
            Assert.True(user.WaitForExit(TimeSpan.FromSeconds(30)));
        }

        /// <remarks>
        /// 파워포인트 COM 개체를 이 메서드 안에서만 참조해서, 끝난 뒤 GC로 모두 해제할 수 있게 한다.
        /// </remarks>
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static HiddenPowerPoint CheckMacroSecurityWithUserPowerPoint()
        {
            // 사용자가 쓰던 파워포인트를 흉내냄 (문서가 열려 있고 매크로 보안 설정이 기본값)
            var user = new HiddenPowerPoint();
            var userApplication = GetApplication(user);
            userApplication.AutomationSecurity = AutomationSecurityLow;
            var presentation = userApplication.Presentations.Add(0);
            try
            {
                // 파워포인트는 하나만 실행되므로 사용자가 쓰던 파워포인트에 연결됨
                var powerpoint = new HiddenPowerPoint();
                Assert.Equal(AutomationSecurityForceDisable, (int)GetApplication(powerpoint).AutomationSecurity);

                // 열린 문서가 있으면 종료하지 않고 매크로 보안 설정을 되돌림
                powerpoint.Dispose();
                Assert.False(powerpoint.HasQuit);
                Assert.Equal(AutomationSecurityLow, (int)userApplication.AutomationSecurity);
            }
            finally
            {
                presentation.Close();
                user.Dispose();
            }
            return user;
        }

        [Fact]
        public void TestWaitForExit()
        {
            // 파워포인트를 잘 끝내는지 확인하는 테스트이므로
            // 파워포인트가 이미 켜졌으면 테스트를 건너뜀
            if (IsPowerPointRunning())
            {
                return;
            }

            var powerpoint = new HiddenPowerPoint();
            powerpoint.Dispose();
            Assert.True(powerpoint.HasQuit);

            // COM 참조를 모두 해제한 뒤에 기다려야 파워포인트가 끝남
            GC.Collect();
            GC.WaitForPendingFinalizers();

            // 다음 실행이 종료 중인 파워포인트에 연결되지 않도록, 기다린 뒤에는 파워포인트가 남아 있지 않아야 함
            Assert.True(powerpoint.WaitForExit(TimeSpan.FromSeconds(30)));
            Assert.False(IsPowerPointRunning());
        }
    }
}
