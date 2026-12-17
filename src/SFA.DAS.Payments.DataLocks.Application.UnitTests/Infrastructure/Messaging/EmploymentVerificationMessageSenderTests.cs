using System;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Moq;
using NServiceBus;
using NUnit.Framework;
using SFA.DAS.EmploymentVerificationService.Messages.Learner.Commands;
using SFA.DAS.Payments.DataLocks.Application.Infrastructure.Messaging;

namespace SFA.DAS.Payments.DataLocks.Application.UnitTests.Infrastructure.Messaging
{
    [TestFixture]
    public class EmploymentVerificationMessageSenderTests
    {
        private Mock<IEmploymentVerificationEndpoint> endpointProvider;
        private Mock<IEndpointInstance> endpoint;
        private EmploymentVerificationMessageSender sender;

        [SetUp]
        public void SetUp()
        {
            endpoint = new Mock<IEndpointInstance>();
            endpointProvider = new Mock<IEmploymentVerificationEndpoint>();
            endpointProvider.Setup(x => x.GetEndpoint()).ReturnsAsync(endpoint.Object);
            sender = new EmploymentVerificationMessageSender(endpointProvider.Object);
        }

        [Test]
        public void Constructor_With_Null_Endpoint_Provider_Throws()
        {
            Action act = () => new EmploymentVerificationMessageSender(null);

            act.Should().Throw<ArgumentNullException>();
        }

        [Test]
        public async Task Publish_VerifyEmployed_Publishes_The_Message_To_The_Endpoint()
        {
            var message = new VerifyEmployed { CorrelationId = Guid.NewGuid(), ApprenticeshipId = 1 };

            await sender.Publish(message);

            endpoint.Verify(x => x.Publish(message, It.IsAny<PublishOptions>(), It.IsAny<CancellationToken>()), Times.Once);
        }

        [Test]
        public async Task Publish_VerifyEmployed_With_Null_Message_Throws_And_Does_Not_Publish()
        {
            Func<Task> act = () => sender.Publish((VerifyEmployed)null);

            await act.Should().ThrowAsync<ArgumentNullException>();
            endpoint.Verify(x => x.Publish(It.IsAny<object>(), It.IsAny<PublishOptions>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Test]
        public async Task Publish_VerifyNotEmployed_Publishes_The_Message_To_The_Endpoint()
        {
            var message = new VerifyNotEmployed { CorrelationId = Guid.NewGuid(), ApprenticeshipId = 1 };

            await sender.Publish(message);

            endpoint.Verify(x => x.Publish(message, It.IsAny<PublishOptions>(), It.IsAny<CancellationToken>()), Times.Once);
        }

        [Test]
        public async Task Publish_VerifyNotEmployed_With_Null_Message_Throws_And_Does_Not_Publish()
        {
            Func<Task> act = () => sender.Publish((VerifyNotEmployed)null);

            await act.Should().ThrowAsync<ArgumentNullException>();
            endpoint.Verify(x => x.Publish(It.IsAny<object>(), It.IsAny<PublishOptions>(), It.IsAny<CancellationToken>()), Times.Never);
        }
    }
}
