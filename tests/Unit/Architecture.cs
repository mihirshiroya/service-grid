using System.Xml.Linq;

public class Architecture
{
    [Fact]
    public void ModulesAreIndependent()
    {
        var root = Path.GetFullPath("../../../../../src/Modules", AppContext.BaseDirectory);
        var projects = Directory.GetFiles(root, "*.csproj", SearchOption.AllDirectories);
        Assert.Equal(10, projects.Length);
        foreach (var project in projects)
            Assert.Empty(XDocument.Load(project).Descendants("ProjectReference"));
    }
}
