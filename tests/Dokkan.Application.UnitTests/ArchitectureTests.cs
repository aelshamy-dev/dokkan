using System.Reflection;

namespace Dokkan.Application.UnitTests;

/// <summary>Guards the Clean Architecture dependency rule: Domain -> nothing, Application -> Domain only.</summary>
public class ArchitectureTests
{
    private static IEnumerable<string> DokkanReferences(Assembly assembly) =>
        assembly.GetReferencedAssemblies()
            .Select(a => a.Name!)
            .Where(n => n.StartsWith("Dokkan.", StringComparison.Ordinal));

    [Fact]
    public void Domain_depends_on_no_other_layer() =>
        Assert.Empty(DokkanReferences(typeof(Domain.Common.BaseEntity).Assembly));

    [Fact]
    public void Application_depends_only_on_Domain() =>
        Assert.Equal(["Dokkan.Domain"], DokkanReferences(typeof(DependencyInjection).Assembly));

    [Fact]
    public void Infrastructure_does_not_depend_on_Api() =>
        Assert.DoesNotContain("Dokkan.Api", DokkanReferences(typeof(Infrastructure.DependencyInjection).Assembly));

    [Fact]
    public void Application_does_not_reference_Identity_or_SqlServer()
    {
        var names = typeof(DependencyInjection).Assembly.GetReferencedAssemblies().Select(a => a.Name!).ToList();
        Assert.DoesNotContain(names, n => n.Contains("Identity", StringComparison.Ordinal) || n.Contains("SqlServer", StringComparison.Ordinal));
    }
}
