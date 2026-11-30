using SMDWin.Services;
using Xunit;

namespace SMDWin.Tests
{
    // Space usage › right-click › Move to Recycle Bin: the folders that must never be removed from there.
    public class SpaceProtectedFolderTests
    {
        [Theory]
        [InlineData(@"C:\")]
        [InlineData(@"C:\Windows")]
        [InlineData(@"C:\Windows\System32\DriverStore")]
        [InlineData(@"C:\Program Files")]
        [InlineData(@"C:\Program Files (x86)\Steam")]
        [InlineData(@"C:\ProgramData\Microsoft")]
        [InlineData(@"C:\Users")]
        [InlineData(@"C:\Users\Paul")]
        [InlineData(@"C:\Users\Paul\AppData")]
        [InlineData(@"D:\System Volume Information")]
        [InlineData(@"D:\$Recycle.Bin")]
        [InlineData("")]
        public void SystemFolders_AreProtected(string path) => Assert.True(SpaceCleanup.IsProtectedFolder(path));

        [Theory]
        [InlineData(@"C:\Users\Paul\Downloads\old-iso")]
        [InlineData(@"C:\Users\Paul\AppData\Local\Temp")]
        [InlineData(@"D:\Backups\2019")]
        [InlineData(@"C:\Games\OldGame")]
        public void OrdinaryFolders_CanBeRemoved(string path) => Assert.False(SpaceCleanup.IsProtectedFolder(path));
    }
}
