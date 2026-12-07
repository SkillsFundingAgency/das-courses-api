using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SFA.DAS.Courses.Domain.Configuration;

namespace SFA.DAS.Courses.Api.AppStart
{
    public sealed class SharePointClientSecretHolder
    {
        public string Value { get; set; }
    }

    public sealed class SharePointClientSecretLoader : IHostedService
    {
        private readonly TeamsNotificationConfiguration _configuration;
        private readonly SharePointClientSecretHolder _secretHolder;
        private readonly IKeyVaultSecretClient _secretClient;
        private readonly ILogger<SharePointClientSecretLoader> _logger;

        public SharePointClientSecretLoader(
            IOptions<TeamsNotificationConfiguration> options,
            SharePointClientSecretHolder secretHolder,
            IKeyVaultSecretClient secretClient,
            ILogger<SharePointClientSecretLoader> logger)
        {
            _configuration = options.Value;
            _secretHolder = secretHolder;
            _secretClient = secretClient;
            _logger = logger;
        }

        // notifications are best effort, so a failure here is logged rather than stopping the API from starting
        public async Task StartAsync(CancellationToken cancellationToken)
        {
            try
            {
                await LoadSecret(cancellationToken);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                _logger.LogError(e, "Failed to load the SharePoint client secret; standards import alerts will be sent without a report link");
            }
        }

        private async Task LoadSecret(CancellationToken cancellationToken)
        {
            var keyVaultIdentifier = _configuration.SharePointClientSecretConfiguration?.KeyVaultIdentifier;
            var keyVaultSecretName = _configuration.SharePointClientSecretConfiguration?.KeyVaultSecretName;
            var settings = new[]
            {
                _configuration.SharePointTenantId,
                _configuration.SharePointClientId,
                keyVaultIdentifier,
                keyVaultSecretName
            };
            var hasCrossTenantSetting = Array.Exists(settings, value => !string.IsNullOrWhiteSpace(value));

            if (!hasCrossTenantSetting)
            {
                return;
            }

            if (Array.Exists(settings, value => string.IsNullOrWhiteSpace(value)))
            {
                throw new InvalidOperationException(
                    "SharePointTenantId, SharePointClientId, SharePointClientSecretConfiguration:KeyVaultIdentifier and KeyVaultSecretName must all be configured for cross-tenant SharePoint access.");
            }

            var secret = await _secretClient.GetSecretAsync(keyVaultIdentifier, keyVaultSecretName, cancellationToken);

            if (string.IsNullOrWhiteSpace(secret))
            {
                throw new InvalidOperationException("The SharePoint client secret retrieved from Key Vault is empty.");
            }

            _secretHolder.Value = secret;
        }

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
