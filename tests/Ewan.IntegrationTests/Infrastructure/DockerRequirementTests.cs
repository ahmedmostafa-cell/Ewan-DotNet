using DotNet.Testcontainers.Builders;

namespace Ewan.IntegrationTests.Infrastructure;

/// <summary>Spec FR-019: a missing Docker engine surfaces as an explicit failure with the prerequisite named.</summary>
[Trait("Category", "S001")]
public sealed class DockerRequirementTests
{
    [Fact]
    public async Task Docker_unavailable_becomes_an_explicit_failure()
    {
        var unavailable = new InvalidOperationException(
            "Docker is either not running or misconfigured. Please ensure that Docker is running.");

        var act = () => DockerRequirement.StartAsync(() => throw unavailable);

        (await act.Should().ThrowAsync<InvalidOperationException>())
            .WithMessage(DockerRequirement.Message)
            .WithInnerException<InvalidOperationException>();
    }

    [Fact]
    public async Task Testcontainers_docker_unavailable_exception_is_recognised_by_type()
    {
        var typed = new DockerUnavailableException("no endpoint");

        var act = () => DockerRequirement.StartAsync(() => throw typed);

        (await act.Should().ThrowAsync<InvalidOperationException>())
            .WithMessage(DockerRequirement.Message)
            .WithInnerException<DockerUnavailableException>();
    }

    [Fact]
    public async Task Docker_unavailable_nested_inside_another_exception_is_recognised()
    {
        var wrapped = new AggregateException(new HttpRequestException("connect to npipe://./pipe/dockerDesktopLinuxEngine failed"));

        var act = () => DockerRequirement.StartAsync(() => throw wrapped);

        (await act.Should().ThrowAsync<InvalidOperationException>()).WithMessage(DockerRequirement.Message);
    }

    [Fact]
    public async Task Unrelated_start_failures_pass_through_unchanged()
    {
        var unrelated = new TimeoutException("container readiness timed out");

        var act = () => DockerRequirement.StartAsync(() => throw unrelated);

        (await act.Should().ThrowAsync<TimeoutException>()).Which.Should().BeSameAs(unrelated);
    }

    [Fact]
    public async Task Successful_start_completes()
    {
        var started = false;

        await DockerRequirement.StartAsync(() => { started = true; return Task.CompletedTask; });

        started.Should().BeTrue();
    }
}
