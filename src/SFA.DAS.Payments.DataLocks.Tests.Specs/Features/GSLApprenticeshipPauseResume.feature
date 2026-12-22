Feature: PV2-4352 CoC: AS Earnings Calc - Enable Payments Service to Handle GSL Apprenticeship Pause/Resume Payments via DL

As the Payments Service
I want GSL Apprenticeship earnings received from the AS Earnings Calc to be processed through the Payments Data-Locks Service
So that employer Pause/Resume status can be applied to GSL Apprenticeship earnings and the payable and non-payable earnings can 
continue through the existing downstream services.

Scenario Outline: Route GSL Apprenticeship earnings through Data-Locks
Given GSL Apprenticeship earnings are received from the AS Earnings Calc
When the earnings are processed
Then they are passed through the Payments Data-Locks Service for validation
And they are processed using the existing Data-Locks validation flow

Scenario Outline: Apply Pause status to GSL Apprenticeship earnings
Given GSL Apprenticeship earnings are being processed
And the training is currently paused
When the earnings are validated by the Payments Data-Locks Service
Then the applicable on-programme earnings are not added to Payable Earnings
And the paused earnings are added to Non-Payable Earnings

Scenario Outline: Apply Resume status to GSL Apprenticeship earnings
Given training has been resumed following a previous pause
When subsequent GSL Apprenticeship earnings are processed
Then the pause status no longer prevents eligible earnings from being added to Payable Earnings