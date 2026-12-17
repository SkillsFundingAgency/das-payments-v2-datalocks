using System;
using FluentAssertions;
using NUnit.Framework;
using SFA.DAS.EmploymentVerificationService.Messages.Learner.Commands;
using SFA.DAS.EmploymentVerificationService.Messages.Learner.Events;
using SFA.DAS.Payments.DataLocks.Application.Infrastructure.Messaging;

namespace SFA.DAS.Payments.DataLocks.Application.UnitTests.Infrastructure.Messaging
{
    [TestFixture]
    public class EmploymentVerificationEndpointConfigurationFactoryTests
    {
        [TestCase(typeof(VerifyNotEmployed))]
        [TestCase(typeof(VerifyEmployed))]
        public void Verification_Requests_Are_Published_As_Events(Type type)
        {
            EmploymentVerificationEndpointConfigurationFactory.IsEmploymentVerificationEvent(type).Should().BeTrue();
        }

        [TestCase(typeof(VerifyNotEmployed))]
        [TestCase(typeof(VerifyEmployed))]
        public void Verification_Requests_Are_Not_Defined_As_Commands(Type type)
        {
            EmploymentVerificationEndpointConfigurationFactory.IsEmploymentVerificationCommand(type).Should().BeFalse();
        }

        [TestCase(typeof(VerifyNotEmployedCompleted))]
        [TestCase(typeof(VerifyNotEmployedFailed))]
        [TestCase(typeof(VerifyEmploymentCompleted))]
        public void Verification_Responses_Are_Events_And_Not_Commands(Type type)
        {
            EmploymentVerificationEndpointConfigurationFactory.IsEmploymentVerificationEvent(type).Should().BeTrue();
            EmploymentVerificationEndpointConfigurationFactory.IsEmploymentVerificationCommand(type).Should().BeFalse();
        }

        [Test]
        public void Types_Outside_The_Employment_Verification_Namespace_Are_Neither()
        {
            EmploymentVerificationEndpointConfigurationFactory.IsEmploymentVerificationEvent(typeof(string)).Should().BeFalse();
            EmploymentVerificationEndpointConfigurationFactory.IsEmploymentVerificationCommand(typeof(string)).Should().BeFalse();
        }
    }
}
