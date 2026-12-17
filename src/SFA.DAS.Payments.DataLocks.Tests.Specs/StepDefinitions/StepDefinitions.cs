using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestPlatform.CommunicationUtilities;
using SFA.DAS.CommitmentsV2.Messages.Events;
using SFA.DAS.EmploymentVerificationService.Messages.Learner.Commands;
using SFA.DAS.EmploymentVerificationService.Messages.Learner.Events;
using SFA.DAS.Payments.Model.Core.Entities;
using UUIDNext;

namespace SFA.DAS.Payments.DataLocks.Tests.Specs.StepDefinitions
{
    [Binding]
    public sealed class StepDefinitions
    {
        private const string ApprenticeshipCreatedEventKey = nameof(ApprenticeshipCreatedEvent);
        private const string VerifyNotEmployedCompletedKey = nameof(VerifyNotEmployedCompleted);
        private const string VerifyNotEmployedKey = nameof(VerifyNotEmployed);

        private readonly ScenarioContext scenarioContext;
        private readonly MessagingContext messagingContext;
        private readonly TestSession testSession;

        public StepDefinitions(
            ScenarioContext scenarioContext,
            MessagingContext messagingContext,
            TestSession testSession)
        {
            this.scenarioContext = scenarioContext;
            this.messagingContext = messagingContext;
            this.testSession = testSession;
        }

        [Given("a new apprenticeship has been approved")]
        public async Task GivenANewApprenticeshipHasBeenApprovedAsync()
        {
            var message = CommonStepDefinitions.CreateApprovedApprenticeship(testSession);

            await testSession.DataContext.AddApprenticeshipAsync(message);

            scenarioContext.Set(message, ApprenticeshipCreatedEventKey);
        }

        [When("the payments service receives the ApprenticeshipCreated message")]
        public async Task WhenThePaymentsServiceReceivesTheApprenticeshipCreatedMessage()
        {
            var message = GetCreatedEvent();
            await testSession.DASMessageContext.Send(message);
        }

        [Given("a VerifyNotEmployed request has been published")]
        public async Task GivenAVerifyNotEmployedRequestHasBeenPublishedAsync()
        {
            await GivenANewApprenticeshipHasBeenApprovedAsync();

            var apprenticeshipId = GetCreatedEvent().ApprenticeshipId;
            var correlationId = Uuid.NewDatabaseFriendly(Database.SqlServer);

            await testSession.DataContext
                .AddApprenticeshipEmploymentVerificationAsync(apprenticeshipId, correlationId, EmploymentValidationStatus.Pending);

            var verifyNotEmployed = new VerifyNotEmployed
            {
                ApprenticeshipId = apprenticeshipId,
                CorrelationId = correlationId
            };

            scenarioContext.Set(verifyNotEmployed, VerifyNotEmployedKey);
        }

        [When("the payments service receives a VerifyNotEmployedCompleted message")]
        public void WhenThePaymentsServiceReceivesAVerifyNotEmployedCompletedMessageAsync()
        {
            var verifyNotEmployed = GetVerifyNotEmployed();
            var verifyNotEmployedCompleted = new VerifyNotEmployedCompleted
            {
                ApprenticeshipId = verifyNotEmployed.ApprenticeshipId,
                CorrelationId = verifyNotEmployed.CorrelationId
            };

            scenarioContext.Set(verifyNotEmployedCompleted, VerifyNotEmployedCompletedKey);
        }

        [Given(@"result contains NotEmployed=(.*)")]
        [When(@"result contains NotEmployed=(.*)")]
        public async Task GivenResultContainsNotEmployedAsync(
            bool notEmployed)
        {
            var message = GetCompletedEvent();

            message.NotEmployed = notEmployed;

            scenarioContext.Set(message, VerifyNotEmployedCompletedKey);

            await testSession.DASMessageContext.Send(message);
        }

        [When("the response is matched to the stored request")]
        public void WhenTheResponseIsMatchedToTheStoredRequest()
        {
            // Intentional no-op.
        }

        [Then(@"the stored request is updated with Pre-Employment Status set to ""(.*)""")]
        public async Task ThenTheStoredRequestIsUpdatedWithPreEmploymentStatusSetTo(string status)
        {
            var completedMessage = GetCompletedEvent();

            var expectedStatus = Enum.Parse<EmploymentValidationStatus>(status, true);

            var apprenticeshipId = completedMessage.ApprenticeshipId
                                   ?? throw new InvalidOperationException(
                                       "VerifyNotEmployedCompleted must include an ApprenticeshipId.");

            ApprenticeshipEmploymentVerificationModel? record = null;

            await testSession.WaitForIt(
                async () =>
                {
                    record = await testSession.DataContext
                        .ApprenticeshipEmploymentVerification
                        .AsNoTracking()
                        .SingleOrDefaultAsync(x =>
                            x.ApprenticeshipId == apprenticeshipId &&
                            x.PreEmploymentCorrelationId == completedMessage.CorrelationId);

                    return record?.PreEmploymentStatus == (byte)expectedStatus;
                },
                $"Employment verification record was not updated to {expectedStatus}");

            record.Should().NotBeNull();

            record!.PreEmploymentStatus.Should().Be((byte)expectedStatus);
        }

        private ApprenticeshipCreatedEvent GetCreatedEvent()
        {
            return scenarioContext.Get<ApprenticeshipCreatedEvent>(ApprenticeshipCreatedEventKey);
        }

        private VerifyNotEmployedCompleted GetCompletedEvent()
        {
            return scenarioContext.Get<VerifyNotEmployedCompleted>(VerifyNotEmployedCompletedKey);
        }

        private VerifyNotEmployed GetVerifyNotEmployed()
        {
            return scenarioContext.Get<VerifyNotEmployed>(VerifyNotEmployedKey);
        }
    }
}