using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestPlatform.CommunicationUtilities;
using SFA.DAS.CommitmentsV2.Messages.Events;
using SFA.DAS.CommitmentsV2.Types;
using SFA.DAS.EmploymentVerificationService.Messages.Learner.Commands;
using SFA.DAS.EmploymentVerificationService.Messages.Learner.Events;
using SFA.DAS.Payments.DataLocks.Tests.Specs.Handlers;
using SFA.DAS.Payments.Model.Core.Entities;
using System.Globalization;
using UUIDNext;

namespace SFA.DAS.Payments.DataLocks.Tests.Specs.StepDefinitions
{
    [Binding]
    public sealed class StepDefinitions
    {
        private const string ApprenticeshipCreatedEventKey = nameof(ApprenticeshipCreatedEvent);
        private const string VerifyNotEmployedCompletedKey = nameof(VerifyNotEmployedCompleted);
        private const string VerifyNotEmployedKey = nameof(VerifyNotEmployed);
        private const string VerifyNotEmployedFailedKey = nameof(VerifyNotEmployedFailed);
        private const string ApprenticeshipEmploymentVerificationKey = nameof(ApprenticeshipEmploymentVerificationModel);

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

        [BeforeScenario]
        public void BeforeScenario()
        {
            VerifyNotEmployedHandler.ReceivedMessages.Clear();
        }

        [AfterScenario]
        public async Task CleanUpEmploymentVerification()
        {
            if (!scenarioContext.ContainsKey(ApprenticeshipCreatedEventKey))
            {
                return;
            }

            var apprenticeship = GetCreatedEvent();

            await testSession.DataContext
                .ClearApprenticeshipEmploymentVerificationHistoryAsync(apprenticeship.ApprenticeshipId);

            await testSession.DataContext
                .ClearApprenticeshipEmploymentVerificationAsync(apprenticeship.ApprenticeshipId);

            await testSession.DataContext
                .ClearApprenticeshipAsync(apprenticeship.ApprenticeshipId);
        }

        [Given("a new apprenticeship has been approved")]
        public async Task GivenANewApprenticeshipHasBeenApprovedAsync()
        {
            var message = new ApprenticeshipCreatedEvent
            {
                ApprenticeshipId = testSession.GenerateId(int.MaxValue - 1) + 1,
                StandardUId = "ST0116_1.2",
                TrainingCourseVersion = "1.2",
                TrainingCourseOption = "",
                AgreedOn = new DateTime(2026, 10, 12, 9, 41, 27, DateTimeKind.Utc),
                CreatedOn = new DateTime(2026, 10, 12, 9, 41, 27, DateTimeKind.Utc),
                Uln = "1234567890",
                ProviderId = 10005077,
                AccountId = 30060,
                AccountLegalEntityId = 2818,
                AccountLegalEntityPublicHashedId = "XEGE5X",
                LegalEntityName = "Example Manufacturing Ltd",
                StartDate = new DateTime(2026, 11, 1),
                EndDate = new DateTime(2028, 5, 1),
                PriceEpisodes =
                [
                    new PriceEpisode
                    {
                        FromDate = new DateTime(2026, 11, 1),
                        ToDate = null,
                        Cost = 12000m,
                        TrainingPrice = 10500m,
                        EndPointAssessmentPrice = 1500m
                    }
                ],
                TrainingType = (ProgrammeType)0,
                DeliveryModel = DeliveryModel.Regular,
                TrainingCode = "91",
                TransferSenderId = null,
                ApprenticeshipEmployerTypeOnApproval =
                    CommitmentsV2.Types.ApprenticeshipEmployerType.NonLevy,
                ContinuationOfId = 1755210,
                DateOfBirth = new DateTime(2004, 3, 15),
                ActualStartDate = null,
                FirstName = "Alex",
                LastName = "Example",
                ApprenticeshipHashedId = "V7NM8R",
                LearnerDataId = 48211,
                LearningType = SFA.DAS.Common.Domain.Types.LearningType.Apprenticeship
            };

            await testSession.DataContext.AddApprenticeshipAsync(message);

            scenarioContext.Set(message, ApprenticeshipCreatedEventKey);
        }

        [Given("the employer is non levy")]
        public void WhenTheEmployerIsNonLevy()
        {
            var message = GetCreatedEvent();

            message.ApprenticeshipEmployerTypeOnApproval = CommitmentsV2.Types.ApprenticeshipEmployerType.NonLevy;

            scenarioContext.Set(message, ApprenticeshipCreatedEventKey);
        }

        [Given("the learning start date is on {int} Oct {int}")]
        public void WhenTheLearningStartDateIsOnOrAfterNdOct(int day, int year)
        {
            var message = GetCreatedEvent();

            message.StartDate = new DateTime(year, 10, day);

            scenarioContext.Set(message, ApprenticeshipCreatedEventKey);
        }

        [Given("the learner is aged under {int} at the learning start date")]
        public void WhenTheLearnerIsAgedUnderAtTheLearningStartDate(int age)
        {
            var message = GetCreatedEvent();

            message.DateOfBirth = message.StartDate.AddYears(-age).AddDays(1);

            scenarioContext.Set(message, ApprenticeshipCreatedEventKey);
        }

        [When("the payments service receives the ApprenticeshipCreated message")]
        public async Task WhenThePaymentsServiceReceivesTheApprenticeshipCreatedMessage()
        {
            var message = GetCreatedEvent();
            await testSession.DASMessageContext.Send(message);
        }

        [Then(@"the payments service creates and publishes a VerifyNotEmployed request with the following details mapped from the incoming message")]
        public async Task ThenThePaymentsServiceCreatesAndPublishesAVerifyNotEmployedRequestAsync(Table table)
        {
            var apprenticeship = GetCreatedEvent();
            VerifyNotEmployed? message = null;

            await testSession.WaitForIt(
                () =>
                {
                    message = VerifyNotEmployedHandler
                        .GetMessages(apprenticeship.ApprenticeshipId)
                        .SingleOrDefault();

                    return message != null;
                },
                "VerifyNotEmployed message was not received");

            foreach (var row in table.Rows)
            {
                var field = row["Outgoing VerifyNotEmployed command"];
                var expected = row["Maps from incoming ApprenticeshipCreatedEvent"];

                switch (field)
                {
                    case "ULN":
                        message?.ULN.Should().Be(long.Parse(apprenticeship.Uln));
                        break;

                    case "ApprenticeshipId":
                        message?.ApprenticeshipId.Should().Be(apprenticeship.ApprenticeshipId);
                        break;

                    case "EmployerAccountIdentifier":
                        message?.EmployerAccountIdentifier.Should().Be(apprenticeship.AccountId);
                        break;

                    case "StartDate":
                        {
                            var expectedDate = expected switch
                            {
                                "Learning Start date - 150 days"
                                    => apprenticeship.StartDate.Date.AddDays(-150),

                                _ => DateTime.ParseExact(
                                    expected,
                                    "dd/MM/yyyy",
                                    CultureInfo.InvariantCulture)
                            };

                            message?.StartDate.Should().Be(expectedDate);
                            break;
                        }

                    case "DurationInDays":
                        message?.DurationInDays.Should().Be(int.Parse(expected));
                        break;

                    default:
                        throw new ArgumentException($"Unsupported field '{field}'");
                }
            }
        }

        [Then("the payments service stores the request details with a status of {string}")]
        public async Task ThenThePaymentsServiceStoresTheRequestDetailsWithAStatusOf(string status)
        {
            var apprenticeship = GetCreatedEvent();
            var message = VerifyNotEmployedHandler.GetMessages(apprenticeship.ApprenticeshipId).Single();

            var expectedStatus = Enum.Parse<EmploymentValidationStatus>(status, true);

            ApprenticeshipEmploymentVerificationModel? record = null;

            await testSession.WaitForIt(
                async () =>
                {
                    record = await testSession.DataContext
                        .ApprenticeshipEmploymentVerification
                        .AsNoTracking()
                        .SingleOrDefaultAsync(x =>
                            x.ApprenticeshipId == apprenticeship.ApprenticeshipId &&
                            x.PreEmploymentCorrelationId == message.CorrelationId);

                    return record?.PreEmploymentStatus == (byte)expectedStatus;
                },
                $"Employment verification record was not updated to {expectedStatus}");

            record.Should().NotBeNull();
            record!.PreEmploymentStatus.Should().Be((byte)expectedStatus);
        }

        [Given("a VerifyNotEmployed request has been published")]
        [Given("a VerifyNotEmployed request has been published previously")]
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

        [When("the payments service receives a VerifyNotEmployedFailed message")]
        [When("the VerifyNotEmployedFailed event is processed")]
        public async Task WhenThePaymentsServiceReceivesAVerifyNotEmployedFailedMessageAsync()
        {
            var verifyNotEmployed = GetVerifyNotEmployed();
            var verifyNotEmployedFailed = new VerifyNotEmployedFailed
            {
                ApprenticeshipId = verifyNotEmployed.ApprenticeshipId,
                CorrelationId = verifyNotEmployed.CorrelationId
            };

            scenarioContext.Set(verifyNotEmployedFailed, VerifyNotEmployedFailedKey);

            await testSession.DASMessageContext.Send(verifyNotEmployedFailed);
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
            long apprenticeshipId = 0;
            Guid correlationId = Guid.Empty;
            ApprenticeshipEmploymentVerificationModel? record = null;

            var expectedStatus = Enum.Parse<EmploymentValidationStatus>(status, true);

            switch (expectedStatus)
            {
                case EmploymentValidationStatus.Employed:
                case EmploymentValidationStatus.NotEmployed:
                    var completedMessage = GetCompletedEvent();
                    apprenticeshipId = completedMessage.ApprenticeshipId ?? throw new InvalidOperationException("ApprenticeshipId is null");
                    correlationId = completedMessage.CorrelationId;
                    break;

                case EmploymentValidationStatus.Failed:
                    var failedMessage = GetFailedEvent();
                    apprenticeshipId = failedMessage.ApprenticeshipId ?? throw new InvalidOperationException("ApprenticeshipId is null");
                    correlationId = failedMessage.CorrelationId;
                    break;

                default:
                    throw new ArgumentOutOfRangeException(nameof(status), expectedStatus, null);
            }

            await testSession.WaitForIt(
                async () =>
                {
                    record = await testSession.DataContext
                        .ApprenticeshipEmploymentVerification
                        .AsNoTracking()
                        .SingleOrDefaultAsync(x =>
                            x.ApprenticeshipId == apprenticeshipId &&
                            x.PreEmploymentCorrelationId == correlationId);

                    return record?.PreEmploymentStatus == (byte)expectedStatus;
                },
                $"Employment verification record was not updated to {expectedStatus}");

            record.Should().NotBeNull();

            record!.PreEmploymentStatus.Should().Be((byte)expectedStatus);
        }

        [Given("the details of that request are currently stored in the SQL table")]
        public async Task GivenTheDetailsOfThatRequestAreCurrentlyStoredInTheSqlTableAsync()
        {
            var request = GetVerifyNotEmployed();
            var apprenticeshipId = GetCreatedEvent().ApprenticeshipId;

            var record = await testSession.DataContext
                .ApprenticeshipEmploymentVerification
                .AsNoTracking()
                .SingleOrDefaultAsync(x =>
                    x.ApprenticeshipId == apprenticeshipId &&
                    x.PreEmploymentCorrelationId == request.CorrelationId);

            record.Should().NotBeNull(
                $"the verification record for apprenticeship {apprenticeshipId} should already exist");

            scenarioContext.Set(record!, ApprenticeshipEmploymentVerificationKey);
        }

        [When("the VerifyNotEmployedCompleted event is processed")]
        public async Task WhenTheVerifyNotEmployedCompletedEventIsProcessedAsync()
        {
            var request = GetVerifyNotEmployed();
            var response = new VerifyNotEmployedCompleted
            {
                ApprenticeshipId = request.ApprenticeshipId,
                CorrelationId = request.CorrelationId,
                NotEmployed = true
            };

            scenarioContext.Set(response, VerifyNotEmployedCompletedKey);
            await messagingContext.Send(response);
        }

        [When("the SQL table is updated with the response details")]
        public async Task WhenTheSqlTableIsUpdatedWithTheResponseDetailsAsync()
        {
            long apprenticeshipId;
            Guid correlationId;
            EmploymentValidationStatus expectedStatus;

            if (scenarioContext.ContainsKey(VerifyNotEmployedFailedKey))
            {
                var response = GetFailedEvent();
                apprenticeshipId = response.ApprenticeshipId
                    ?? throw new InvalidOperationException("ApprenticeshipId is null.");
                correlationId = response.CorrelationId;
                expectedStatus = EmploymentValidationStatus.Failed;
            }
            else
            {
                var response = GetCompletedEvent();
                apprenticeshipId = response.ApprenticeshipId
                    ?? throw new InvalidOperationException("ApprenticeshipId is null.");
                correlationId = response.CorrelationId;
                expectedStatus = response.NotEmployed
                    ? EmploymentValidationStatus.NotEmployed
                    : EmploymentValidationStatus.Employed;
            }

            ApprenticeshipEmploymentVerificationModel? currentRecord = null;

            await testSession.WaitForIt(
                async () =>
                {
                    currentRecord = await testSession.DataContext
                        .ApprenticeshipEmploymentVerification
                        .AsNoTracking()
                        .SingleOrDefaultAsync(x =>
                            x.ApprenticeshipId == apprenticeshipId &&
                            x.PreEmploymentCorrelationId == correlationId);

                    return currentRecord?.PreEmploymentStatus == (byte)expectedStatus;
                },
                $"Employment verification record was not updated to {expectedStatus}");

            currentRecord.Should().NotBeNull();
        }

        [Then("the previously stored record is copied to the history table")]
        public async Task ThenThePreviouslyStoredRecordIsCopiedToTheHistoryTableAsync()
        {
            var previousRecord = GetApprenticeshipEmploymentVerification();

            var historyRecord = await testSession.DataContext
                .ApprenticeshipEmploymentVerificationHistory
                .AsNoTracking()
                .SingleOrDefaultAsync(x =>
                    x.ApprenticeshipId == previousRecord.ApprenticeshipId &&
                    x.PreEmploymentCorrelationId == previousRecord.PreEmploymentCorrelationId);

            historyRecord.Should().NotBeNull();

            historyRecord!.PreEmploymentStatus.Should().Be(previousRecord.PreEmploymentStatus);
            historyRecord.PreEmploymentCorrelationId.Should().Be(previousRecord.PreEmploymentCorrelationId);
            historyRecord.CreationDate.Should().Be(previousRecord.CreationDate);
            historyRecord.UpdateDate.Should().Be(previousRecord.UpdateDate);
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

        private VerifyNotEmployedFailed GetFailedEvent()
        {
            return scenarioContext.Get<VerifyNotEmployedFailed>(VerifyNotEmployedFailedKey);
        }

        private ApprenticeshipEmploymentVerificationModel GetApprenticeshipEmploymentVerification()
        {
            return scenarioContext.Get<ApprenticeshipEmploymentVerificationModel>(ApprenticeshipEmploymentVerificationKey);
        }
    }
}