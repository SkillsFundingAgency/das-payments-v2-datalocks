using NServiceBus;
using SFA.DAS.EmploymentVerificationService.Messages.Learner.Commands;
using SFA.DAS.Payments.Core.Configuration;
using System;

namespace SFA.DAS.Payments.DataLocks.Application.Infrastructure.Messaging
{
    public interface IEmploymentVerificationEndpointConfigurationFactory
    {
        EndpointConfiguration Create();
    }

    public class EmploymentVerificationEndpointConfigurationFactory : IEmploymentVerificationEndpointConfigurationFactory
    {
        private readonly IConfigurationHelper configHelper;
        private readonly IApplicationConfiguration applicationConfiguration;

        public EmploymentVerificationEndpointConfigurationFactory(IConfigurationHelper configHelper, IApplicationConfiguration config)
        {
            this.configHelper = configHelper ?? throw new ArgumentNullException(nameof(configHelper));
            this.applicationConfiguration = config ?? throw new ArgumentNullException(nameof(config));
        }

        public EndpointConfiguration Create()
        {
            var endpointConfiguration = new EndpointConfiguration(applicationConfiguration.EndpointName);

            var conventions = endpointConfiguration.Conventions();

            conventions.DefiningCommandsAs(type =>
                type != typeof(VerifyNotEmployed)
                && (type.Namespace?.StartsWith("SFA.DAS.EmploymentVerificationService") ?? false)
                && (type.Namespace?.Contains(".Commands") ?? false));

            conventions.DefiningEventsAs(type =>
                type == typeof(VerifyNotEmployed)
                || ((type.Namespace?.StartsWith("SFA.DAS.EmploymentVerificationService") ?? false)
                    && (type.Namespace?.Contains(".Events") ?? false)));

            endpointConfiguration.UseSerialization<NewtonsoftJsonSerializer>();

            var transport = endpointConfiguration.UseTransport<AzureServiceBusTransport>();

            transport.ConnectionString(
                configHelper.GetConnectionString("DASServiceBusConnectionString"));

            endpointConfiguration.SendOnly();

            return endpointConfiguration;
        }
    }
}