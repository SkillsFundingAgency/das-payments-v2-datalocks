@hiring_earning
Feature: PV2-4423 Hiring Payments: Request a missing instalment employment check

As the payments service
We need to request an instalment employment check when earnings with a hiring payment are processed and no check has been requested
So that we can ensure that the apprentice is still employed before the employer hiring payment is made

Scenario: First hiring earning received and no first instalment check has been requested
Given a new apprenticeship has been approved
And the learning start date is on 2 Oct 2026
And the apprenticeship is set up to receive earnings
And the apprenticeship has a pre-employment result of "NotEmployed" and no instalment employment check has been requested
When the payments service receives the Earning Events earning containing a first hiring payment
Then the payments service creates and publishes a VerifyEmployed request with the following details mapped from the incoming message
| Outgoing VerifyEmployed command | Maps from incoming ApprenticeshipCreatedEvent |
| ULN                             | Uln                                           |
| ApprenticeshipId                | ApprenticeshipId                              |
| EmployerAccountIdentifier       | AccountId                                     |
| StartDate                       | The current date                              |
| DurationInDays                  | 1                                             |
And the payments service stores the first instalment request details with a status of "Pending"


Scenario: Second hiring earning received and no second instalment check has been requested
Given a new apprenticeship has been approved
And the learning start date is on 2 Oct 2026
And the apprenticeship is set up to receive earnings
And the apprenticeship has a pre-employment result of "NotEmployed" and no instalment employment check has been requested
When the payments service receives the Earning Events earning containing a second hiring payment
Then the payments service creates and publishes a VerifyEmployed request with the following details mapped from the incoming message
| Outgoing VerifyEmployed command | Maps from incoming ApprenticeshipCreatedEvent |
| ULN                             | Uln                                           |
| ApprenticeshipId                | ApprenticeshipId                              |
| EmployerAccountIdentifier       | AccountId                                     |
| StartDate                       | The current date                              |
| DurationInDays                  | 1                                             |
And the payments service stores the second instalment request details with a status of "Pending"


Scenario: Hiring earning received and the pre-employment result is not available
Given a new apprenticeship has been approved
And the learning start date is on 2 Oct 2026
And the apprenticeship is set up to receive earnings
And the apprenticeship has a pre-employment result of "Pending" and no instalment employment check has been requested
When the payments service receives the Earning Events earning containing a first hiring payment
Then the payments service does not request an instalment employment check


Scenario: Hiring earning received for a levy employer
Given a new apprenticeship has been approved
And the employer is levy
And the learning start date is on 2 Oct 2026
And the apprenticeship is set up to receive earnings
And the apprenticeship has a pre-employment result of "NotEmployed" and no instalment employment check has been requested
When the payments service receives the Earning Events earning containing a first hiring payment
Then the payments service does not request an instalment employment check
