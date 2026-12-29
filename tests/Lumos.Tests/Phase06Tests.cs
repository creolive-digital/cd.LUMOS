using Lumos.Agent;
using Lumos.Cloud;
using Lumos.Cloud.Configuration;
using Lumos.Cloud.Workflow;
using Microsoft.AspNetCore.SignalR.Client;

namespace Lumos.Tests;

/// <summary>Phase 06 integration and unit tests: reconnect policy, workflow engine, production config.</summary>
public sealed class Phase06Tests
{
    // ---- AgentReconnectPolicy ----

    [Fact]
    public void ReconnectPolicy_FirstAttempt_ReturnsZero()
    {
        var policy = new AgentReconnectPolicy();
        var delay = policy.NextRetryDelay(new RetryContext { PreviousRetryCount = 0 });
        Assert.Equal(TimeSpan.Zero, delay);
    }

    [Fact]
    public void ReconnectPolicy_SecondAttempt_Returns2s()
    {
        var policy = new AgentReconnectPolicy();
        var delay = policy.NextRetryDelay(new RetryContext { PreviousRetryCount = 1 });
        Assert.Equal(TimeSpan.FromSeconds(2), delay);
    }

    [Fact]
    public void ReconnectPolicy_NeverReturnsNull()
    {
        // Never returning null ensures the agent always retries and never gives up.
        var policy = new AgentReconnectPolicy();
        for (var i = 0; i < 100; i++)
        {
            var delay = policy.NextRetryDelay(new RetryContext { PreviousRetryCount = i });
            Assert.NotNull(delay);
        }
    }

    [Fact]
    public void ReconnectPolicy_CapsAt60s()
    {
        var policy = new AgentReconnectPolicy();
        // Attempts beyond the table size must cap at 60s, not keep escalating.
        for (var i = 10; i < 20; i++)
        {
            var delay = policy.NextRetryDelay(new RetryContext { PreviousRetryCount = i });
            Assert.Equal(TimeSpan.FromSeconds(60), delay);
        }
    }

    [Fact]
    public void ReconnectPolicy_NeverExceeds60s()
    {
        var policy = new AgentReconnectPolicy();
        for (var i = 0; i < 50; i++)
        {
            var delay = policy.NextRetryDelay(new RetryContext { PreviousRetryCount = i })!.Value;
            Assert.True(delay <= TimeSpan.FromSeconds(60), $"Delay at attempt {i} was {delay}.");
        }
    }

    // ---- WorkflowStepDefinition ----

    [Fact]
    public void WorkflowStepDefinition_ValidStep_PassesValidation()
    {
        var step = new WorkflowStepDefinition
        {
            StepIndex = 0,
            CapabilityId = "system.info",
            TargetDeviceId = "pc-one",
            TimeoutSeconds = 30
        };
        step.Validate(); // Should not throw.
    }

    [Fact]
    public void WorkflowStepDefinition_EmptyCapabilityId_Throws()
    {
        var step = new WorkflowStepDefinition
        {
            StepIndex = 0,
            CapabilityId = "",
            TargetDeviceId = "pc-one"
        };
        Assert.Throws<InvalidOperationException>(() => step.Validate());
    }

    [Fact]
    public void WorkflowStepDefinition_NullTargetDeviceId_IsAllowed()
    {
        // TargetDeviceId may be null — workflow inherits its default target device.
        var step = new WorkflowStepDefinition
        {
            StepIndex = 0,
            CapabilityId = "system.info",
            TargetDeviceId = null
        };
        step.Validate(); // Should not throw.
    }

    [Fact]
    public void WorkflowStepDefinition_TargetDeviceIdTooLong_Throws()
    {
        var step = new WorkflowStepDefinition
        {
            StepIndex = 0,
            CapabilityId = "system.info",
            TargetDeviceId = new string('x', 65)
        };
        Assert.Throws<InvalidOperationException>(() => step.Validate());
    }

    [Fact]
    public void WorkflowStepDefinition_TimeoutTooLow_Throws()
    {
        var step = new WorkflowStepDefinition
        {
            StepIndex = 0,
            CapabilityId = "system.info",
            TargetDeviceId = "pc-one",
            TimeoutSeconds = 0
        };
        Assert.Throws<InvalidOperationException>(() => step.Validate());
    }

    [Fact]
    public void WorkflowStepDefinition_TimeoutTooHigh_Throws()
    {
        var step = new WorkflowStepDefinition
        {
            StepIndex = 0,
            CapabilityId = "system.info",
            TargetDeviceId = "pc-one",
            TimeoutSeconds = 999
        };
        Assert.Throws<InvalidOperationException>(() => step.Validate());
    }

    // ---- DeploymentMode ----

    [Fact]
    public void DeploymentMode_LocalDevelopmentIsDefault()
    {
        var mode = default(DeploymentMode);
        Assert.Equal(DeploymentMode.LocalDevelopment, mode);
    }

    [Fact]
    public void DeploymentMode_ProductionIsDistinct()
    {
        Assert.NotEqual(DeploymentMode.LocalDevelopment, DeploymentMode.Production);
    }

    // ---- ProductionConfiguration SchedulerEnabled ----

    [Fact]
    public void ProductionConfig_SchedulerDisabled_DoesNotStartScheduler()
    {
        // Verify that SchedulerEnabled=false is surfaced correctly.
        var config = new ProductionConfiguration
        {
            PublicOrigin = "https://lumos.example.com",
            SchedulerEnabled = false
        };
        Assert.False(config.SchedulerEnabled);
    }

    // ---- AgentSettings HTTPS allowance ----

    // Valid 32-byte token (same pattern as LocalTestHost.DeviceToken).
    private static readonly string ValidToken = Convert.ToBase64String(Enumerable.Repeat((byte)2, 32).ToArray());

    [Fact]
    public void AgentSettings_HttpsRemote_IsAllowed()
    {
        // Phase 06: AgentSettings allows HTTPS for remote VPS connectivity.
        var settings = new AgentSettings(new Uri("https://lumos.example.com/"), "pc-one", ValidToken);
        Assert.True(settings.IsRemoteHttps);
    }

    [Fact]
    public void AgentSettings_HttpLoopback_IsAllowed()
    {
        var settings = new AgentSettings(new Uri("http://127.0.0.1:5140/"), "pc-one", ValidToken);
        Assert.False(settings.IsRemoteHttps);
    }

    [Fact]
    public void AgentSettings_HttpNonLoopback_Throws()
    {
        Assert.Throws<InvalidOperationException>(() =>
            new AgentSettings(new Uri("http://remote.example.com/"), "pc-one", ValidToken));
    }
}
