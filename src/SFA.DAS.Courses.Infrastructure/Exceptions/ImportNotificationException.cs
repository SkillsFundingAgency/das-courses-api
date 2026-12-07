using System;

namespace SFA.DAS.Courses.Infrastructure.Exceptions
{
    public class ImportNotificationException : Exception
    {
        // Graph error code/request id are safe to log (no secrets) and help correlate upload failures with Graph-side diagnostics
        public string GraphErrorCode { get; }
        public string GraphRequestId { get; }
        public string ResponseBody { get; }

        public ImportNotificationException(
            string message,
            Exception innerException = null,
            string graphErrorCode = null,
            string graphRequestId = null,
            string responseBody = null)
            : base(message, innerException)
        {
            GraphErrorCode = graphErrorCode;
            GraphRequestId = graphRequestId;
            ResponseBody = responseBody;
        }
    }
}
