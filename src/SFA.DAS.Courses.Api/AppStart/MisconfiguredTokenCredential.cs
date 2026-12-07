using System;
using System.Threading;
using System.Threading.Tasks;
using Azure.Core;

namespace SFA.DAS.Courses.Api.AppStart
{
    public sealed class MisconfiguredTokenCredential : TokenCredential
    {
        private readonly string _message;

        public MisconfiguredTokenCredential(string message)
        {
            _message = message;
        }

        public override AccessToken GetToken(TokenRequestContext requestContext, CancellationToken cancellationToken)
            => throw new InvalidOperationException(_message);

        public override ValueTask<AccessToken> GetTokenAsync(TokenRequestContext requestContext, CancellationToken cancellationToken)
            => throw new InvalidOperationException(_message);
    }
}
