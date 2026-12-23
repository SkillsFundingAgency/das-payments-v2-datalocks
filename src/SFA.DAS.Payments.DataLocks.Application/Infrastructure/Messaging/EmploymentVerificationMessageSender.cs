using System;
using System.Threading.Tasks;
using NServiceBus;
using SFA.DAS.EmploymentVerificationService.Messages.Learner.Commands;

namespace SFA.DAS.Payments.DataLocks.Application.Infrastructure.Messaging
{
    public interface IEmploymentVerificationMessageSender
    {
        Task Publish(VerifyNotEmployed message);
        Task Publish(VerifyEmployed message);
    }

    public class EmploymentVerificationMessageSender : IEmploymentVerificationMessageSender
    {
        private readonly IEmploymentVerificationEndpoint endpointProvider;

        public EmploymentVerificationMessageSender(
            IEmploymentVerificationEndpoint endpointProvider)
        {
            this.endpointProvider = endpointProvider
                ?? throw new ArgumentNullException(nameof(endpointProvider));
        }

        public async Task Publish(VerifyNotEmployed message)
        {
            if (message == null)
            {
                throw new ArgumentNullException(nameof(message));
            }

            var endpoint = await endpointProvider.GetEndpoint().ConfigureAwait(false);
            await endpoint.Publish(message).ConfigureAwait(false);
        }

        public async Task Publish(VerifyEmployed message)
        {
            if (message == null)
            {
                throw new ArgumentNullException(nameof(message));
            }

            var endpoint = await endpointProvider.GetEndpoint().ConfigureAwait(false);
            await endpoint.Publish(message).ConfigureAwait(false);
        }
    }
}