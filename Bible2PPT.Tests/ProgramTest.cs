using System.IO;
using Microsoft.Data.Sqlite;
using Xunit;

namespace Bible2PPT.Tests
{
    public class ProgramTest
    {
        [Theory]
        [InlineData("Data Source=bible-v3.db", "bible-v3.db")]
        [InlineData("Data Source=data\\build-v3.db", "data\\build-v3.db")]
        public void ResolveSqliteConnectionString_RelativePath_IsUnderProgramDirectory(string connectionString, string relativePath)
        {
            var resolved = new SqliteConnectionStringBuilder(Program.ResolveSqliteConnectionString(connectionString));

            Assert.Equal(Path.Combine(AppConfig.DatabaseWorkingDirectory, relativePath), resolved.DataSource);
        }

        [Fact]
        public void ResolveSqliteConnectionString_RelativePath_IgnoresWorkingDirectory()
        {
            var previous = Directory.GetCurrentDirectory();
            try
            {
                // 바로 가기 등으로 다른 작업 폴더에서 실행해도 프로그램 폴더의 DB를 사용
                Directory.SetCurrentDirectory(Path.GetTempPath());
                var resolved = new SqliteConnectionStringBuilder(Program.ResolveSqliteConnectionString("Data Source=bible-v3.db"));

                Assert.Equal(Path.Combine(AppConfig.DatabaseWorkingDirectory, "bible-v3.db"), resolved.DataSource);
            }
            finally
            {
                Directory.SetCurrentDirectory(previous);
            }
        }

        [Theory]
        [InlineData(@"Data Source=C:\data\bible-v3.db", @"C:\data\bible-v3.db")]
        [InlineData("Data Source=:memory:", ":memory:")]
        [InlineData("Data Source=file:bible?mode=memory&cache=shared", "file:bible?mode=memory&cache=shared")]
        public void ResolveSqliteConnectionString_KeepsAbsoluteAndMemoryDataSource(string connectionString, string expected)
        {
            var resolved = new SqliteConnectionStringBuilder(Program.ResolveSqliteConnectionString(connectionString));

            Assert.Equal(expected, resolved.DataSource);
        }
    }
}
