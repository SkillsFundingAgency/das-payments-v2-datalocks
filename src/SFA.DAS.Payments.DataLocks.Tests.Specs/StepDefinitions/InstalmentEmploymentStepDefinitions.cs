using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using SFA.DAS.CommitmentsV2.Messages.Events;
using SFA.DAS.EmploymentVerificationService.Messages.Learner.Commands;
using SFA.DAS.Payments.DataLocks.Tests.Specs.Handlers;
using SFA.DAS.Payments.Model.Core.Entities;

namespace SFA.DAS.Payments.DataLocks.Tests.Specs.StepDefinitions
{
    [Binding]
    [Scope(Tag = "hiring_earning")]
    public sealed class InstalmentEmploymentStepDefinitions
    {
        private const string ApprenticeshipCreatedEventKey = nameof(ApprenticeshipCreatedEvent);
        private const int NoRequestObservationSeconds = 10;

        private readonly ScenarioContext scenarioContext;
        private readonly TestSession testSession;

        public InstalmentEmploymentStepDefinitions(
            ScenarioContext scenarioContext,
            TestSession testSession)
        {
            this.scenarioContext = scenarioContext;
            this.testSession = testSession;
        }

        [Given("the apprenticeship has a pre-employment result of {string} and no instalment employment check has been requested")]
        public async Task GivenTheApprenticeshipHasAPreEmploymentResultAndNoInstalmentCheck(string preEmploymentStatus)
        {
            await testSession.DataContext.AddApprenticeshipEmploymentVerificationWithInstalmentsAsync(
                GetCreatedEvent().ApprenticeshipId,
                Guid.NewGuid(),
                Enum.Parse<EmploymentValidationStatus>(preEmploymentStatus, true),
                EmploymentValidationStatus.NotChecked);
        }

        [Then("the payments service creates and publishes a VerifyEmployed request with the following details mapped from the incoming message")]
        public async Task ThenThePaymentsServicePublishesAVerifyEmployedRequest(Table table)
        {
            var apprenticeship = GetCreatedEvent();
            VerifyEmployed? message = null;

            await testSession.WaitForIt(
                () =>
                {
                    message = VerifyEmployedHandler
                        .GetMessages(apprenticeship.ApprenticeshipId)
                        .SingleOrDefault();

                    return message != null;
                },
                "VerifyEmployed message was not received");

            message.Should().NotBeNull();

            foreach (var row in table.Rows)
            {
                var field = row["Outgoing VerifyEmployed command"];
                var expected = row["Maps from incoming ApprenticeshipCreatedEvent"];

                switch (field)
                {
                    case "ULN":
                        message!.ULN.Should().Be(long.Parse(apprenticeship.Uln));
                        break;

                    case "ApprenticeshipId":
                        message!.ApprenticeshipId.Should().Be(apprenticeship.ApprenticeshipId);
                        break;

                    case "EmployerAccountIdentifier":
                        message!.EmployerAccountIdentifier.Should().Be(apprenticeship.AccountId);
                        break;

                    case "StartDate":
                        expected.Should().Be("The current date");
                        message!.StartDate.Should().BeCloseTo(DateTime.UtcNow.Date, TimeSpan.FromDays(1));
                        break;

                    case "DurationInDays":
                        message!.DurationInDays.Should().Be(int.Parse(expected));
                        break;

                    default:
                        throw new ArgumentException($"Unsupported field '{field}'");
                }
            }
        }

        [Then("the payments service stores the {word} instalment request details with a status of {string}")]
        public async Task ThenThePaymentsServiceStoresTheInstalmentRequestDetails(string ordinal, string status)
        {
            var apprenticeship = GetCreatedEvent();
            var message = VerifyEmployedHandler.GetMessages(apprenticeship.ApprenticeshipId).Single();
            var expectedStatus = Enum.Parse<EmploymentValidationStatus>(status, true);
            var isFirst = IsFirst(ordinal);

            ApprenticeshipEmploymentVerificationModel? record = null;

            await testSession.WaitForIt(
                async () =>
                {
                    record = await testSession.DataContext
                        .ApprenticeshipEmploymentVerification
                        .AsNoTracking()
                        .SingleOrDefaultAsync(x => x.ApprenticeshipId == apprenticeship.ApprenticeshipId);

                    return record != null && InstalmentStatus(record, isFirst) == (byte)expectedStatus;
                },
                $"The {ordinal} instalment verification record was not updated to {expectedStatus}");

            record.Should().NotBeNull();
            InstalmentCorrelationId(record!, isFirst).Should().Be(message.CorrelationId);
            InstalmentStatus(record!, !isFirst).Should().Be((byte)EmploymentValidationStatus.NotChecked);
            InstalmentCorrelationId(record!, !isFirst).Should().BeNull();
        }

        [Then("the payments service does not request an instalment employment check")]
        public async Task ThenThePaymentsServiceDoesNotRequestAnInstalmentEmploymentCheck()
        {
            var apprenticeshipId = GetCreatedEvent().ApprenticeshipId;

            await Task.Delay(TimeSpan.FromSeconds(NoRequestObservationSeconds));

            VerifyEmployedHandler.GetMessages(apprenticeshipId).Should().BeEmpty();

            var record = await testSession.DataContext
                .ApprenticeshipEmploymentVerification
                .AsNoTracking()
                .SingleOrDefaultAsync(x => x.ApprenticeshipId == apprenticeshipId);

            record.Should().NotBeNull();
            record!.FirstHiringGrantStatus.Should().Be((byte)EmploymentValidationStatus.NotChecked);
            record.FirstHiringGrantCorrelationId.Should().BeNull();
            record.SecondHiringGrantStatus.Should().Be((byte)EmploymentValidationStatus.NotChecked);
            record.SecondHiringGrantCorrelationId.Should().BeNull();
        }

        private static bool IsFirst(string ordinal)
        {
            return ordinal.ToLowerInvariant() switch
            {
                "first" => true,
                "second" => false,
                _ => throw new ArgumentException($"Unsupported instalment '{ordinal}'")
            };
        }

        private static byte InstalmentStatus(ApprenticeshipEmploymentVerificationModel record, bool first)
        {
            return first ? record.FirstHiringGrantStatus : record.SecondHiringGrantStatus;
        }

        private static Guid? InstalmentCorrelationId(ApprenticeshipEmploymentVerificationModel record, bool first)
        {
            return first ? record.FirstHiringGrantCorrelationId : record.SecondHiringGrantCorrelationId;
        }

        private ApprenticeshipCreatedEvent GetCreatedEvent()
        {
            return scenarioContext.Get<ApprenticeshipCreatedEvent>(ApprenticeshipCreatedEventKey);
        }
    }
}
