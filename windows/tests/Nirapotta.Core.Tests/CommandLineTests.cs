using Nirapotta.Core.Autoruns;

namespace Nirapotta.Core.Tests;

public class CommandLineTests
{
    [Theory]
    [InlineData(@"""C:\Program Files\App\app.exe"" --start", @"C:\Program Files\App\app.exe", "--start", false)]
    [InlineData(@"C:\Windows\System32\svchost.exe -k netsvcs", @"C:\Windows\System32\svchost.exe", "-k netsvcs", false)]
    [InlineData(@"C:\Program Files\Vendor App\svc.exe -k", @"C:\Program Files\Vendor App\svc.exe", "-k", true)]
    [InlineData(@"rundll32.exe shell32.dll,Control_RunDLL", "rundll32.exe", "shell32.dll,Control_RunDLL", false)]
    [InlineData("notepad", "notepad", "", false)]
    [InlineData("", null, "", false)]
    public void Parses(string command, string? image, string args, bool unquoted)
    {
        var p = CommandLine.Parse(command);
        Assert.Equal(image, p.Image);
        Assert.Equal(args, p.Arguments);
        Assert.Equal(unquoted, p.UnquotedSpace);
    }

    [Fact]
    public void ExpandsEnvironmentVariables()
    {
        var p = CommandLine.Parse(@"%SystemRoot%\system32\cmd.exe /c x", s => s.Replace("%SystemRoot%", @"C:\Windows", StringComparison.Ordinal));
        Assert.Equal(@"C:\Windows\system32\cmd.exe", p.Image);
    }

    [Theory]
    [InlineData(@"C:\Users\a\AppData\Local\Temp\x.exe", "temp,userprofile")]
    [InlineData(@"C:\Users\a\Downloads\x.exe", "downloads,userprofile")]
    [InlineData(@"C:\Program Files (x86)\App\x.exe", "programfiles")]
    [InlineData(@"C:\Windows\System32\x.exe", "windows")]
    [InlineData(@"C:\ProgramData\Vendor\x.exe", "programdata")]
    public void ClassifiesFolders(string path, string expected) =>
        Assert.Equal(expected.Split(',').Order(), Folders.Classify(path).Order());
}

public class UserEnvironmentTests
{
    [Fact]
    public void ExpandsAgainstTheUsersProfileNotTheServices()
    {
        var expanded = UserEnvironment.Expand(@"""%LOCALAPPDATA%\Discord\Update.exe"" --start", @"C:\Users\rina", s => s.Replace("%SystemRoot%", @"C:\Windows", StringComparison.Ordinal));
        Assert.Equal(@"""C:\Users\rina\AppData\Local\Discord\Update.exe"" --start", expanded);
    }

    [Fact]
    public void LeavesMachineVariablesToTheFallback()
    {
        Assert.Equal(@"C:\Windows\x.exe", UserEnvironment.Expand(@"%SystemRoot%\x.exe", @"C:\Users\a", s => s.Replace("%SystemRoot%", @"C:\Windows", StringComparison.Ordinal)));
    }
}
