using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestPlatform.CommunicationUtilities;
using SFA.DAS.CommitmentsV2.Messages.Events;
using SFA.DAS.CommitmentsV2.Types;
using SFA.DAS.Payments.DataLocks.Tests.Specs.Handlers;
using SFA.DAS.Payments.EarningEvents.Messages.Events;
using SFA.DAS.Payments.Messages.Common.Events;
using SFA.DAS.Payments.Model.Core;
using SFA.DAS.Payments.Model.Core.Entities;
using SFA.DAS.Payments.Model.Core.Incentives;
using SFA.DAS.Payments.Model.Core.OnProgramme;
using System.Collections.ObjectModel;
using System.Data.SqlTypes;
using System.Globalization;
using UUIDNext;

namespace SFA.DAS.Payments.DataLocks.Tests.Specs.StepDefinitions
{
    [Binding]
    public sealed class GSLApprenticeshipPauseResumeSteps
    {
        private readonly ScenarioContext scenarioContext;
        private readonly TestSession testSession;

        public GSLApprenticeshipPauseResumeSteps(
            ScenarioContext scenarioContext,
            TestSession testSession)
        {
            this.scenarioContext = scenarioContext;
            this.testSession = testSession;
        }

        [BeforeScenario]
        public void BeforeScenario()
        {
            EarningFailedDataLockMatchingHandler.ReceivedEvents.Clear();
            PayableEarningEventHandler.ReceivedEvents.Clear();
        }

        [AfterScenario]
        public async Task CleanUpApprenticeshipAsync()
        {
            var apprenticeship = scenarioContext.Get<ApprenticeshipModel>("ApprenticeshipModel");
            await testSession.DataContext.ClearApprenticeshipAsync(apprenticeship.Id);
        }

        [Given("GSL Apprenticeship earnings are received from the AS Earnings Calc")]
        public async Task GivenGSLApprenticeshipEarningsAreReceivedFromTheASEarningsCalcAsync()
        {
            var earningsEvent = await CreateGSLApprenticeshipEarningsEventAsync();
            scenarioContext.Set(earningsEvent, "GSLApprenticeshipEarningsEvent");
        }

        [When("the earnings are processed")]
        public async Task WhenTheEarningsAreProcessedAsync()
        {
            var earningsEvent = scenarioContext.Get<GSLApprenticeshipEarningsEvent>("GSLApprenticeshipEarningsEvent");
            await testSession.PV2MessageContext.Send(earningsEvent);
        }

        [Then("they are passed through the Payments Data-Locks Service for validation")]
        public async Task ThenTheyArePassedThroughThePaymentsData_LocksServiceForValidationAsync()
        {
            var earningsEvent = scenarioContext
                .Get<GSLApprenticeshipEarningsEvent>("GSLApprenticeshipEarningsEvent");

            await testSession.WaitForIt(
                () =>
                    PayableEarningEventHandler.ReceivedEvents.Any(
                        x => x.EarningEventId == earningsEvent.EventId)
                    ||
                    EarningFailedDataLockMatchingHandler.ReceivedEvents.Any(
                        x => x.EarningEventId == earningsEvent.EventId),
                $"No Data-Locks output was published for earning event {earningsEvent.EventId}.");
        }

        [Then("they are processed using the existing Data-Locks validation flow")]
        public void ThenTheyAreProcessedUsingTheExistingData_LocksValidationFlow()
        {
            var earningsEvent = scenarioContext
                .Get<GSLApprenticeshipEarningsEvent>("GSLApprenticeshipEarningsEvent");

            var payableEvent = PayableEarningEventHandler.GetEvents(earningsEvent.EventId).SingleOrDefault();

            var failedEvent = EarningFailedDataLockMatchingHandler.GetEvents(earningsEvent.EventId).SingleOrDefault();

            (payableEvent != null || failedEvent != null)
                .Should().BeTrue("Data-Locks should produce at least one output event");

            if (payableEvent != null)
            {
                payableEvent.OnProgrammeEarnings.Should().NotBeNullOrEmpty();

                var periods = payableEvent.OnProgrammeEarnings
                    .SelectMany(x => x.Periods)
                    .ToList();

                periods.Should().NotBeEmpty();
                periods.Should().OnlyContain(
                    x => x.DataLockFailures == null || !x.DataLockFailures.Any());
            }

            if (failedEvent != null)
            {
                failedEvent.OnProgrammeEarnings.Should().NotBeNullOrEmpty();

                var periods = failedEvent.OnProgrammeEarnings
                    .SelectMany(x => x.Periods)
                    .ToList();

                periods.Should().NotBeEmpty();
                periods.Should().OnlyContain(
                    x => x.DataLockFailures != null && x.DataLockFailures.Any());
            }
        }
      
        private async Task<GSLApprenticeshipEarningsEvent> CreateGSLApprenticeshipEarningsEventAsync()
        {
            var apprenticeshipId = 1234567899;
            const long uln = 1234567890;
            const long ukprn = 10000000;
            const long accountId = 100001;

            var startDate = new DateTime(2026, 8, 1);
            var endDate = new DateTime(2027, 7, 31);
            const decimal agreedPrice = 12000m;
            const string priceEpisodeIdentifier = "25-1-01/08/2026";
            const string fundingLineType = "19+ Apprenticeship (Employer on App Service)";

            var apprenticeship = new ApprenticeshipModel
            {
                Id = apprenticeshipId,
                AccountId = accountId,
                AgreementId = "AG1234",
                AgreedOnDate = new DateTime(2024, 12, 15),
                Uln = uln,
                Ukprn = ukprn,
                EstimatedStartDate = new DateTime(2025, 1, 1),
                EstimatedEndDate = endDate,
                Priority = 1,
                StandardCode = 52,
                LegalEntityName = "Example Employer Ltd",
                Status = Payments.Model.Core.Entities.ApprenticeshipStatus.Active,
                IsLevyPayer = true,
                CreationDate = DateTimeOffset.UtcNow,
                ApprenticeshipEmployerType = Payments.Model.Core.Entities.ApprenticeshipEmployerType.Levy,
                LearningType = Payments.Model.Core.Entities.LearningType.Apprenticeship,
                CourseType = CourseType.Apprenticeship,
                CourseCode = "52"
            };
            await testSession.DataContext.AddApprenticeshipAsync(apprenticeship);

            var priceEpisodes = new ApprenticeshipPriceEpisodeModel()
            {
                ApprenticeshipId = apprenticeshipId,
                StartDate = startDate,
                EndDate = endDate,
                Cost = agreedPrice,
                Removed = false
            };
            await testSession.DataContext.AddApprenticeshipPriceEpisodeAsync(priceEpisodes);

            scenarioContext.Set(apprenticeship, "ApprenticeshipModel");

            return new GSLApprenticeshipEarningsEvent
            {
                EventTime = DateTimeOffset.UtcNow,
                EventId = Guid.NewGuid(),
                ExternalEarningsId = Guid.NewGuid(),
                Ukprn = apprenticeship.Ukprn,
                ContractType = ContractType.Act1,
                FundingPlatformType = FundingPlatformType.DigitalApprenticeshipService,
                IlrSubmissionDateTime = SqlDateTime.MinValue.Value,
                StartDate = startDate,
                AgeAtStartOfLearning = 25,
                AgreementId = apprenticeship.AgreementId,

                Learner = new Learner
                {
                    ReferenceNumber = "LEARNER-001",
                    Uln = apprenticeship.Uln
                },

                LearningAim = new LearningAim
                {
                    Reference = "ST0001",
                    ProgrammeType = apprenticeship.ProgrammeType ?? 0,
                    StandardCode = (int)apprenticeship.StandardCode!.Value,
                    CourseCode = apprenticeship.CourseCode,
                    FrameworkCode = apprenticeship.FrameworkCode ?? 0,
                    PathwayCode = apprenticeship.PathwayCode ?? 0,
                    FundingLineType = fundingLineType,
                    SequenceNumber = 0,
                    StartDate = startDate,
                    LearningType = (Payments.Model.Core.Entities.LearningType)apprenticeship.LearningType
                },

                CollectionPeriod = new CollectionPeriod
                {
                    AcademicYear = 2627,
                    Period = 1
                },

                PriceEpisodes = new List<Payments.Model.Core.PriceEpisode>
                {
                    new()
                    {
                        Identifier = priceEpisodeIdentifier,
                        AgreedPrice = agreedPrice,
                        StartDate = startDate,
                        EffectiveTotalNegotiatedPriceStartDate = startDate,
                        CourseStartDate = startDate,
                        PlannedEndDate = endDate,
                        ActualEndDate = null,
                        NumberOfInstalments = 12,
                        InstalmentAmount = 800m,
                        CompletionAmount = 2400m,
                        Completed = false,
                        FundingLineType = fundingLineType
                    }
                },

                OnProgrammeEarnings = new List<OnProgrammeEarning>
                {
                    new()
                    {
                        Type = OnProgrammeEarningType.Learning,
                        Periods = new ReadOnlyCollection<EarningPeriod>(
                            new List<EarningPeriod>
                            {
                                new()
                                {
                                    PriceEpisodeIdentifier = priceEpisodeIdentifier,
                                    Period = 1,
                                    Amount = 800m,
                                    AccountId = apprenticeship.AccountId,
                                    ApprenticeshipId = apprenticeship.Id,
                                    ApprenticeshipEmployerType = apprenticeship.ApprenticeshipEmployerType,
                                    SfaContributionPercentage = 0.75m,
                                    TransferSenderAccountId = null
                                }
                            })
                    }
                },

                IncentiveEarnings = new List<IncentiveEarning>
                {
                    new()
                    {
                        Type = IncentiveEarningType.First16To18EmployerIncentive,
                        Periods = new ReadOnlyCollection<EarningPeriod>(
                            new List<EarningPeriod>
                            {
                                new()
                                {
                                    PriceEpisodeIdentifier = priceEpisodeIdentifier,
                                    Period = 1,
                                    Amount = 500m,
                                    AccountId = apprenticeship.AccountId,
                                    ApprenticeshipId = apprenticeship.Id,
                                    ApprenticeshipEmployerType = apprenticeship.ApprenticeshipEmployerType,
                                    SfaContributionPercentage = 0.75m,
                                    TransferSenderAccountId = null
                                }
                            })
                    }
                }
            };
        }
    }
}