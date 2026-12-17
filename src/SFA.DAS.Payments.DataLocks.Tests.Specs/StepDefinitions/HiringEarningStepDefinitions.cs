using System.Collections.ObjectModel;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using SFA.DAS.CommitmentsV2.Messages.Events;
using SFA.DAS.Payments.DataLocks.Tests.Specs.Handlers;
using SFA.DAS.Payments.EarningEvents.Messages.Events;
using SFA.DAS.Payments.Model.Core;
using SFA.DAS.Payments.Model.Core.Entities;
using SFA.DAS.Payments.Model.Core.Incentives;
using SFA.DAS.Payments.Model.Core.OnProgramme;
using CoreCollectionPeriod = SFA.DAS.Payments.Model.Core.CollectionPeriod;
using CorePriceEpisode = SFA.DAS.Payments.Model.Core.PriceEpisode;

namespace SFA.DAS.Payments.DataLocks.Tests.Specs.StepDefinitions
{
    [Binding]
    [Scope(Tag = "hiring_earning")]
    public sealed class HiringEarningStepDefinitions
    {
        private const long StandardCode = 91;
        private const int StandardProgrammeType = 25;
        private const short CollectionYear = 2627;
        private const byte CollectionPeriod = 4;
        private const string PriceEpisodeIdentifier = "pe-1";
        private const decimal OnProgrammeAmount = 800m;
        private const decimal HiringAmount = 500m;
        private const int AgeAtStartOfLearning = 18;
        private const int NumberOfInstalments = 18;
        private const decimal SfaContributionPercentage = 0.95m;
        private const long LearningAimSequenceNumber = 1;
        private const string ProgrammeAimReference = "ZPROG001";
        private const string FundingLineType = "19+ Apprenticeship (From May 2017) Levy Contract";
        private const string ApprenticeshipCreatedEventKey = nameof(ApprenticeshipCreatedEvent);
        private const long MinimumUniqueUln = 8_000_000_000;
        private const long MaximumUniqueUln = 8_999_999_999;
        private const int NoRequestObservationSeconds = 10;

        private readonly ScenarioContext scenarioContext;
        private readonly MessagingContext messagingContext;
        private readonly TestSession testSession;

        public HiringEarningStepDefinitions(
            ScenarioContext scenarioContext,
            MessagingContext messagingContext,
            TestSession testSession)
        {
            this.scenarioContext = scenarioContext;
            this.messagingContext = messagingContext;
            this.testSession = testSession;
        }

        [AfterScenario("hiring_earning", Order = 1)]
        public async Task ClearApprenticeshipPriceEpisodes()
        {
            if (!scenarioContext.ContainsKey(ApprenticeshipCreatedEventKey))
            {
                return;
            }

            await testSession.DataContext
                .ClearApprenticeshipPriceEpisodesAsync(GetCreatedEvent().ApprenticeshipId);
        }

        [BeforeScenario("hiring_earning")]
        public async Task CreateApprovedApprenticeship()
        {
            var apprenticeship = CommonStepDefinitions.CreateApprovedApprenticeship(testSession);
            apprenticeship.StartDate = new DateTime(2026, 10, 2);

            await testSession.DataContext.AddApprenticeshipAsync(apprenticeship);

            scenarioContext.Set(apprenticeship, ApprenticeshipCreatedEventKey);
        }

        [Given("a new apprenticeship has been approved")]
        public void GivenANewApprenticeshipHasBeenApproved()
        {
        }

        [Given("the learning start date is on 2 Oct 2026")]
        public void GivenTheLearningStartDateIsOn2Oct2026()
        {
        }

        [Given("the apprenticeship is set up to receive earnings")]
        public void GivenTheApprenticeshipIsSetUpToReceiveEarnings()
        {
        }

        [Given("the apprenticeship has no pre-employment check record")]
        public async Task GivenTheApprenticeshipHasNoPreEmploymentCheckRecord()
        {
            await testSession.DataContext
                .ClearApprenticeshipEmploymentVerificationAsync(GetCreatedEvent().ApprenticeshipId);
        }

        [Given(@"the apprenticeship has a pre-employment check record with status ""(.*)""")]
        public async Task GivenTheApprenticeshipHasAPreEmploymentCheckRecordWithStatus(string status)
        {
            var expectedStatus = Enum.Parse<EmploymentValidationStatus>(status, true);

            await testSession.DataContext.AddApprenticeshipEmploymentVerificationAsync(
                GetCreatedEvent().ApprenticeshipId,
                Guid.NewGuid(),
                expectedStatus);
        }

        [When("the payments service receives the Earning Events earning containing a {word} hiring payment")]
        public async Task WhenThePaymentsServiceReceivesAnEarningContainingAHiringPayment(string ordinal)
        {
            var hiringType = ordinal.ToLowerInvariant() switch
            {
                "first" => IncentiveEarningType.FirstEmployerHiringPayment,
                "second" => IncentiveEarningType.SecondEmployerHiringPayment,
                _ => throw new ArgumentException($"Unsupported hiring payment '{ordinal}'")
            };

            var apprenticeship = GetCreatedEvent();
            var uniqueUln = Random.Shared.NextInt64(MinimumUniqueUln, MaximumUniqueUln);
            apprenticeship.Uln = uniqueUln.ToString();
            
            await testSession.DataContext.AddEarningDetailsToApprenticeshipAsync(
                apprenticeship.ApprenticeshipId,
                uniqueUln,
                apprenticeship.StartDate,
                StandardCode,
                StandardProgrammeType,
                apprenticeship.PriceEpisodes[0].Cost,
                apprenticeship.ApprenticeshipEmployerTypeOnApproval == CommitmentsV2.Types.ApprenticeshipEmployerType.Levy
                    ? ApprenticeshipEmployerType.Levy
                    : ApprenticeshipEmployerType.NonLevy);

            await messagingContext.SendToPayments(CreateEarningEvent(apprenticeship, hiringType));
        }

        [Then("the payments service does not request a pre-employment check")]
        public async Task ThenThePaymentsServiceDoesNotRequestAPreEmploymentCheck()
        {
            var apprenticeshipId = GetCreatedEvent().ApprenticeshipId;

            await Task.Delay(TimeSpan.FromSeconds(NoRequestObservationSeconds));

            VerifyNotEmployedHandler.GetMessages(apprenticeshipId).Should().BeEmpty();

            var records = await testSession.DataContext
                .ApprenticeshipEmploymentVerification
                .AsNoTracking()
                .Where(x => x.ApprenticeshipId == apprenticeshipId)
                .ToListAsync();

            records.Should().BeEmpty();
        }

        private ApprenticeshipContractType1EarningEvent CreateEarningEvent(
            ApprenticeshipCreatedEvent apprenticeship,
            IncentiveEarningType hiringType)
        {
            var startDate = apprenticeship.StartDate.Date;
            var price = apprenticeship.PriceEpisodes[0];
            var ukprn = apprenticeship.ProviderId;
            var uln = long.Parse(apprenticeship.Uln);

            return new ApprenticeshipContractType1EarningEvent
            {
                JobId = testSession.JobId,
                EventId = Guid.NewGuid(),
                EventTime = DateTimeOffset.UtcNow,
                Ukprn = ukprn,
                Learner = new Learner { ReferenceNumber = $"hiring-{apprenticeship.ApprenticeshipId}", Uln = uln },
                LearningAim = new LearningAim
                {
                    Reference = ProgrammeAimReference,
                    ProgrammeType = StandardProgrammeType,
                    StandardCode = (int)StandardCode,
                    FundingLineType = FundingLineType,
                    SequenceNumber = LearningAimSequenceNumber,
                    StartDate = startDate
                },
                IlrSubmissionDateTime = DateTime.UtcNow,
                CollectionPeriod = new CoreCollectionPeriod { AcademicYear = CollectionYear, Period = CollectionPeriod },
                CollectionYear = CollectionYear,
                AgeAtStartOfLearning = AgeAtStartOfLearning,
                StartDate = startDate,
                SfaContributionPercentage = SfaContributionPercentage,
                PriceEpisodes =
                [
                    new CorePriceEpisode
                    {
                        Identifier = PriceEpisodeIdentifier,
                        AgreedPrice = price.Cost,
                        TotalNegotiatedPrice1 = price.TrainingPrice ?? 0m,
                        TotalNegotiatedPrice2 = price.EndPointAssessmentPrice,
                        CourseStartDate = startDate,
                        StartDate = startDate,
                        EffectiveTotalNegotiatedPriceStartDate = startDate,
                        PlannedEndDate = apprenticeship.EndDate.Date,
                        NumberOfInstalments = NumberOfInstalments,
                        InstalmentAmount = OnProgrammeAmount,
                        FundingLineType = FundingLineType,
                        LearningAimSequenceNumber = LearningAimSequenceNumber
                    }
                ],
                OnProgrammeEarnings =
                [
                    new OnProgrammeEarning
                    {
                        Type = OnProgrammeEarningType.Learning,
                        Periods = CreatePeriods(OnProgrammeAmount)
                    }
                ],
                IncentiveEarnings =
                [
                    new IncentiveEarning
                    {
                        Type = hiringType,
                        Periods = CreatePeriods(HiringAmount)
                    }
                ]
            };
        }

        private static ReadOnlyCollection<EarningPeriod> CreatePeriods(decimal amount)
        {
            return new ReadOnlyCollection<EarningPeriod>(new List<EarningPeriod>
            {
                new EarningPeriod
                {
                    Period = CollectionPeriod,
                    Amount = amount,
                    PriceEpisodeIdentifier = PriceEpisodeIdentifier
                }
            });
        }

        private ApprenticeshipCreatedEvent GetCreatedEvent()
        {
            return scenarioContext.Get<ApprenticeshipCreatedEvent>(ApprenticeshipCreatedEventKey);
        }
    }
}
