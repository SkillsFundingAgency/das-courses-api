using System;
using System.Threading;
using System.Threading.Tasks;
using Azure.Identity;
using Azure.Security.KeyVault.Secrets;

namespace SFA.DAS.Courses.Api.AppStart
{
    public sealed class AzureKeyVaultSecretClient : IKeyVaultSecretClient
    {
        public async Task<string> GetSecretAsync(string keyVaultIdentifier, string secretName, CancellationToken cancellationToken)
        {
            var vaultUri = new Uri($"https://{keyVaultIdentifier}.vault.azure.net/");
            var secretClient = new SecretClient(vaultUri, new DefaultAzureCredential());
            var secret = await secretClient.GetSecretAsync(secretName, cancellationToken: cancellationToken);
            return secret.Value.Value;
        }
    }
}
