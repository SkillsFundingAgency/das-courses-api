using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NUnit.Framework;
using SFA.DAS.Courses.Api.AppStart;
using SFA.DAS.Courses.Domain.Configuration;

namespace SFA.DAS.Courses.Api.UnitTests.AppStart
{
    [TestFixture]
    public class WhenLoadingSharePointClientSecret
    {
        private const string VaultName = "courses-key-vault";
        private const string SecretName = "SharePointClientSecret";
        private TeamsNotificationConfiguration _configuration;
        private SharePointClientSecretHolder _secretHolder;
        private FakeKeyVaultSecretClient _secretClient;
        private CapturingLogger _logger;
        private SharePointClientSecretLoader _loader;

        [SetUp]
        public void SetUp()
        {
            _configuration = new TeamsNotificationConfiguration();
            _secretHolder = new SharePointClientSecretHolder();
            _secretClient = new FakeKeyVaultSecretClient();
            _logger = new CapturingLogger();
            _loader = new SharePointClientSecretLoader(
                Options.Create(_configuration),
                _secretHolder,
                _secretClient,
                _logger);
        }

        private void VerifyErrorLogged(Func<Exception, bool> exceptionMatches)
        {
            _logger.ErrorExceptions.Should().ContainSingle().Which.Should().Match<Exception>(e => exceptionMatches(e));
        }

        private sealed class CapturingLogger : ILogger<SharePointClientSecretLoader>
        {
            public List<Exception> ErrorExceptions { get; } = new();

            public IDisposable BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception exception, Func<TState, Exception, string> formatter)
            {
                if (logLevel == LogLevel.Error)
                {
                    ErrorExceptions.Add(exception);
                }
            }
        }

        [Test]
        public async Task StartAsync_WhenCrossTenantConfigurationIsComplete_LoadsSecretFromKeyVault()
        {
            ConfigureCrossTenantSettings();
            _secretClient.SecretValue = "test-client-secret";

            await _loader.StartAsync(CancellationToken.None);

            _secretHolder.Value.Should().Be("test-client-secret");
            _secretClient.CallCount.Should().Be(1);
            _secretClient.RequestedVaultName.Should().Be(VaultName);
            _secretClient.RequestedSecretName.Should().Be(SecretName);
        }

        [Test]
        public async Task StartAsync_WhenCrossTenantConfigurationIsAbsent_DoesNotRequestSecret()
        {
            await _loader.StartAsync(CancellationToken.None);

            _secretHolder.Value.Should().BeNull();
            _secretClient.CallCount.Should().Be(0);
        }

        [Test]
        public async Task StartAsync_WhenCrossTenantConfigurationIsIncomplete_LogsWithoutRequestingSecret()
        {
            ConfigureCrossTenantSettings();
            _configuration.SharePointClientId = null;

            await _loader.StartAsync(CancellationToken.None);

            _secretHolder.Value.Should().BeNull();
            _secretClient.CallCount.Should().Be(0);
            VerifyErrorLogged(e => e is InvalidOperationException
                && e.Message == "SharePointTenantId, SharePointClientId, SharePointClientSecretConfiguration:KeyVaultIdentifier and KeyVaultSecretName must all be configured for cross-tenant SharePoint access.");
        }

        [Test]
        public async Task StartAsync_WhenKeyVaultReturnsAnEmptySecret_LogsAndLeavesSecretUnset()
        {
            ConfigureCrossTenantSettings();
            _secretClient.SecretValue = " ";

            await _loader.StartAsync(CancellationToken.None);

            _secretHolder.Value.Should().BeNull();
            VerifyErrorLogged(e => e.Message == "The SharePoint client secret retrieved from Key Vault is empty.");
        }

        [Test]
        public async Task StartAsync_WhenKeyVaultRequestFails_LogsTheFailureAndDoesNotThrow()
        {
            ConfigureCrossTenantSettings();
            var exception = new InvalidOperationException("Key Vault unavailable");
            _secretClient.Exception = exception;

            await _loader.StartAsync(CancellationToken.None);

            _secretHolder.Value.Should().BeNull();
            VerifyErrorLogged(e => ReferenceEquals(e, exception));
        }

        [Test]
        public async Task StartAsync_WhenCancelled_PropagatesTheCancellation()
        {
            ConfigureCrossTenantSettings();
            _secretClient.Exception = new OperationCanceledException();

            var act = () => _loader.StartAsync(CancellationToken.None);

            await act.Should().ThrowAsync<OperationCanceledException>();
        }

        private void ConfigureCrossTenantSettings()
        {
            _configuration.SharePointTenantId = "tenant-id";
            _configuration.SharePointClientId = "client-id";
            _configuration.SharePointClientSecretConfiguration = new SharePointClientSecretConfiguration
            {
                KeyVaultIdentifier = VaultName,
                KeyVaultSecretName = SecretName
            };
        }

        private sealed class FakeKeyVaultSecretClient : IKeyVaultSecretClient
        {
            public int CallCount { get; private set; }
            public string RequestedVaultName { get; private set; }
            public string RequestedSecretName { get; private set; }
            public string SecretValue { get; set; }
            public Exception Exception { get; set; }

            public Task<string> GetSecretAsync(string keyVaultIdentifier, string secretName, CancellationToken cancellationToken)
            {
                CallCount++;
                RequestedVaultName = keyVaultIdentifier;
                RequestedSecretName = secretName;

                if (Exception != null)
                {
                    throw Exception;
                }

                return Task.FromResult(SecretValue);
            }
        }
    }
}
