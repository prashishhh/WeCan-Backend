using System.Xml.Linq;
using Mono.Cecil;
using Xunit;

namespace WeCan.ArchitectureTests;

public sealed class LayerTests
{
    private static readonly DirectoryInfo Root = FindRoot();

    private static DirectoryInfo FindRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory != null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "WeCan.slnx")))
            {
                return directory;
            }
        }

        throw new DirectoryNotFoundException("Could not locate WeCan.slnx from the test output.");
    }

    [Theory]
    [InlineData("Domain", new string[] { })]
    [InlineData("Application", new[] { "Domain" })]
    [InlineData("Infrastructure", new[] { "Application", "Domain" })]
    [InlineData("Api", new[] { "Application", "Infrastructure" })]
    public void ProjectReferencesStayWithinLayer(string layer, string[] allowed)
    {
        var project = ProjectPath(layer);
        var xml = XDocument.Load(project);
        var permitted = allowed.Select(ProjectPath).ToHashSet(StringComparer.Ordinal);
        foreach (var item in xml.Descendants("ProjectReference"))
        {
            var include = item.Attribute("Include")!.Value.Replace('\\', '/');
            Assert.Contains(Path.GetFullPath(include, Path.GetDirectoryName(project)!), permitted);
        }

        if (layer is "Domain" or "Application")
        {
            Assert.Equal("Microsoft.NET.Sdk", xml.Root!.Attribute("Sdk")!.Value);
            Assert.Empty(xml.Descendants("FrameworkReference"));
            Assert.Empty(xml.Descendants("PackageReference"));
        }
    }

    [Theory]
    [InlineData("Domain")]
    [InlineData("Application")]
    [InlineData("Api")]
    public void CompiledTypesRespectBoundaries(string layer)
    {
        using var module = ModuleDefinition.ReadModule(Path.Combine(AppContext.BaseDirectory, $"WeCan.{layer}.dll"));
        foreach (var type in module.GetTypeReferences())
        {
            var assembly = type.Scope.Name;
            if (layer == "Api")
            {
                Assert.NotEqual("WeCan.Domain", assembly);
                Assert.NotEqual("Npgsql", assembly);
                Assert.False(type.Namespace.StartsWith("System.Data", StringComparison.Ordinal), type.FullName);
                Assert.False(assembly.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal), type.FullName);
                if (assembly == "WeCan.Infrastructure")
                {
                    Assert.Equal("WeCan.Infrastructure.DependencyInjection", type.FullName);
                }
            }
            else
            {
                Assert.True(assembly is "System.Runtime" or "netstandard"
                    || assembly.StartsWith("System.", StringComparison.Ordinal)
                    || (layer == "Application" && assembly == "WeCan.Domain"), type.FullName);
                Assert.False(type.Namespace is "System.IO" or "System.Net" or "System.Data"
                    || type.Namespace.StartsWith("System.IO.", StringComparison.Ordinal)
                    || type.Namespace.StartsWith("System.Net.", StringComparison.Ordinal)
                    || type.Namespace.StartsWith("System.Data.", StringComparison.Ordinal), type.FullName);
            }
        }

        foreach (var type in module.GetTypes())
        {
            Assert.DoesNotContain(type.Fields, f => f.IsStatic && !f.IsInitOnly && !f.IsLiteral
                && !f.IsSpecialName && !f.Name.StartsWith('<') && !type.Name.StartsWith('<'));
            foreach (var method in type.Methods.Where(m => m.HasBody))
            {
                if (layer == "Api" && type.FullName != "Program")
                {
                    Assert.DoesNotContain(method.Body.Instructions, i => i.Operand is MemberReference member
                        && member.DeclaringType?.Scope.Name == "WeCan.Infrastructure");
                }

                if (method.IsPublic && !method.IsVirtual && !method.IsSpecialName
                    && method.ReturnType.Namespace == "System.Threading.Tasks"
                    && method.ReturnType.Name is "Task" or "Task`1" or "ValueTask" or "ValueTask`1")
                {
                    Assert.EndsWith("Async", method.Name, StringComparison.Ordinal);
                }
            }
        }
    }

    private static string ProjectPath(string layer) =>
        Path.Combine(Root.FullName, "src", $"WeCan.{layer}", $"WeCan.{layer}.csproj");
}
