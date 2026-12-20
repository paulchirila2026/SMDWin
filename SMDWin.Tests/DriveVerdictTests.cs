using SMDWin.Models;
using SMDWin.Services;
using Xunit;

namespace SMDWin.Tests
{
    // The one verdict of a disk: the same figure and state on every screen.
    public class DriveVerdictTests
    {
        private static NvmeHealthRow Row(string name, string raw, string color = "#22C55E") =>
            new() { Name = name, RawDisplay = raw, TrafficLightColor = color };

        [Fact]
        public void Nvme_LifeLeftIsTheFigure_HeatHistoryDoesNotMakeItWatch()
        {
            // the Lexar NM620 case: SMART score 100, 7 % used, some minutes once spent above the warning temperature
            var d = new DiskHealthEntry { Kind = "NVMe SSD", HealthPercent = 100 };
            d.NvmeHealthRows.Add(Row("Critical Warning", "0x00"));
            d.NvmeHealthRows.Add(Row("Percentage Used", "7%"));
            d.NvmeHealthRows.Add(Row("Warning Composite Temperature Time", "12 min", "#F59E0B"));
            var v = DriveVerdict.Of(d);
            Assert.True(v.HasData);
            Assert.Equal(93, v.Percent);
            Assert.True(v.IsLifeLeft);
            Assert.Equal(DriveVerdict.State.Good, v.Level);
            Assert.Contains("Warning Composite Temperature Time", v.Notes);
        }

        [Fact]
        public void NoSmartData_IsUnknown_NotZeroPercent()
        {
            var v = DriveVerdict.Of(new DiskHealthEntry { Kind = "USB stick", HealthPercent = 0 });
            Assert.False(v.HasData);
            Assert.Equal(DriveVerdict.State.Unknown, v.Level);
            Assert.Equal("—", v.PercentText);
        }

        [Fact]
        public void FailurePrediction_WithoutATable_IsStillFailing()
        {
            // storage audit P1.11: smartctl exit bit 3 (8) and no attributes → critical, not "unknown"
            var v = DriveVerdict.Of(new DiskHealthEntry { Kind = "NVMe SSD", SmartctlExitStatus = 8 });
            Assert.Equal(DriveVerdict.State.Failing, v.Level);
        }

        [Fact]
        public void LifeLeft_IsNotLoweredByAWarning()
        {
            // storage audit P1.10: 98 % life left with a warning stays 98 % — the warning is the state, not a lower figure
            var d = new DiskHealthEntry { Kind = "NVMe SSD", HealthPercent = 100, LastSurfaceBadAreas = 1 };
            d.NvmeHealthRows.Add(Row("Percentage Used", "2%"));
            var v = DriveVerdict.Of(d);
            Assert.Equal(DriveVerdict.State.Watch, v.Level);
            Assert.True(v.IsLifeLeft);
            Assert.Equal(98, v.Percent);
        }

        [Fact]
        public void PendingSectors_AreAWarning_AndTheFigureFollowsTheWord()
        {
            var d = new DiskHealthEntry { Kind = "HDD", RotationRpm = 7200, HealthPercent = 96 };
            d.SmartAttributes.Add(new SmartAttributeEntry { Id = 0xC5, Name = "Current Pending Sector Count", CurrentValue = 100, RawValue = 8 });
            var v = DriveVerdict.Of(d);
            Assert.Equal(DriveVerdict.State.Watch, v.Level);
            Assert.False(v.IsLifeLeft);
            Assert.Equal(80, v.Percent);   // "Warning" never shows more than 80 %
        }

        [Fact]
        public void AFewUnreadableSectors_AreAWarning_ManyAreCritical()
        {
            var d = new DiskHealthEntry { Kind = "HDD", RotationRpm = 7200, HealthPercent = 96 };
            d.SmartAttributes.Add(new SmartAttributeEntry { Id = 0xC6, Name = "Offline Uncorrectable", CurrentValue = 100, RawValue = 3 });
            Assert.Equal(DriveVerdict.State.Watch, DriveVerdict.Of(d).Level);
            d.SmartAttributes[0].RawValue = 150;
            var v = DriveVerdict.Of(d);
            Assert.Equal(DriveVerdict.State.Failing, v.Level);
            Assert.Equal(40, v.Percent);
        }

        [Fact]
        public void OneReportedUncorrectable_IsAWarning_NotCritical()
        {
            // the WD WD5000AAKX case: 0xBB = 1, smartctl PASSED
            var d = new DiskHealthEntry { Kind = "HDD", RotationRpm = 7200, HealthPercent = 79 };
            d.SmartAttributes.Add(new SmartAttributeEntry { Id = 0xBB, Name = "Reported Uncorrectable Errors", CurrentValue = 99, RawValue = 1 });
            Assert.Equal(DriveVerdict.State.Watch, DriveVerdict.Of(d).Level);
        }

        [Fact]
        public void PreFailAttribute_AtThreshold_IsCritical_OldAgeIsAWarning()
        {
            var d = new DiskHealthEntry { Kind = "HDD", RotationRpm = 7200, HealthPercent = 60 };
            d.SmartAttributes.Add(new SmartAttributeEntry { Id = 0x03, Name = "Spin-Up Time", CurrentValue = 20, ThresholdValue = 21, Prefail = true });
            Assert.Equal(DriveVerdict.State.Failing, DriveVerdict.Of(d).Level);
            d.SmartAttributes[0].Prefail = false;
            Assert.Equal(DriveVerdict.State.Watch, DriveVerdict.Of(d).Level);
        }

        [Fact]
        public void LowScoreAlone_DoesNotMakeItCritical()
        {
            // the Kingmax case: no bad counter, wear 53 % (0xE7) — a used SSD, not a failing one
            var d = new DiskHealthEntry { Kind = "SATA SSD", Model = "Kingmax SSD 120GB", HealthPercent = 100 };
            d.SmartAttributes.Add(new SmartAttributeEntry { Id = 0xE7, Name = "SSD Life Left", CurrentValue = 53, RawValue = 47, ThresholdValue = 5 });
            var v = DriveVerdict.Of(d);
            Assert.Equal(DriveVerdict.State.Good, v.Level);
            Assert.Equal(53, v.LifeLeft);
        }

        [Fact]
        public void SkHynix_LifeIsNotTheNormalizedE9()
        {
            // SK hynix SC311: 0xE9 normalized 3, raw 98; smartctl's endurance estimate: 1 % used
            var d = new DiskHealthEntry { Kind = "SATA SSD", Model = "SK hynix SC311 SATA 256GB", HealthPercent = 100 };
            d.SmartAttributes.Add(new SmartAttributeEntry { Id = 0xE9, Name = "Media Wearout Indicator", SmartctlName = "Media_Wearout_Indicator", CurrentValue = 3, RawValue = 98 });
            Assert.Equal(98, DriveVerdict.LifeLeftOf(d));
            d.SmartctlEnduranceUsed = 1;
            var v = DriveVerdict.Of(d);
            Assert.Equal(99, v.LifeLeft);
            Assert.Equal(DriveVerdict.State.Good, v.Level);
        }

        [Fact]
        public void PhisonE9_IsDataWritten_NotLife()
        {
            var d = new DiskHealthEntry { Kind = "SATA SSD", Model = "Some Phison SSD", HealthPercent = 100 };
            d.SmartAttributes.Add(new SmartAttributeEntry { Id = 0xE9, SmartctlName = "Flash_Writes_GiB", CurrentValue = 100, RawValue = 3300 });
            Assert.Null(DriveVerdict.LifeLeftOf(d));
        }

        [Fact]
        public void NvmeTemperatureWarning_IsHeat_NotAFailingDrive()
        {
            var d = new DiskHealthEntry { Kind = "NVMe SSD", HealthPercent = 100 };
            d.NvmeHealthRows.Add(Row("Critical Warning", "0x02", "#F59E0B"));
            d.NvmeHealthRows.Add(Row("Percentage Used", "3%"));
            var v = DriveVerdict.Of(d);
            Assert.Equal(DriveVerdict.State.Good, v.Level);
            Assert.Contains("Critical Warning", v.Notes);
        }

        [Fact]
        public void WornSsd_NeedsAttention_OnlyWhenLittleLifeIsLeft()
        {
            var d = new DiskHealthEntry { Kind = "NVMe SSD", HealthPercent = 100 };
            d.NvmeHealthRows.Add(Row("Percentage Used", "75%"));
            Assert.Equal(DriveVerdict.State.Good, DriveVerdict.Of(d).Level);
            d.NvmeHealthRows[0] = Row("Percentage Used", "92%");
            Assert.Equal(DriveVerdict.State.Watch, DriveVerdict.Of(d).Level);
            // over 100 %: rated endurance used up — life 0, a warning, not "unknown"
            d.NvmeHealthRows[0] = Row("Percentage Used", "130%");
            var v = DriveVerdict.Of(d);
            Assert.Equal(0, v.LifeLeft);
            Assert.Equal(DriveVerdict.State.Watch, v.Level);
        }

        [Fact]
        public void FailedSelfTest_AndSurfaceScanErrors_AreWarnings_SmartctlFailingBitIsCritical()
        {
            var d = new DiskHealthEntry { Kind = "HDD", RotationRpm = 7200, HealthPercent = 100 };
            d.SmartAttributes.Add(new SmartAttributeEntry { Id = 0x09, Name = "Power-On Hours", CurrentValue = 99, RawValue = 1200 });
            Assert.Equal(DriveVerdict.State.Good, DriveVerdict.Of(d).Level);
            d.SelfTestFailed = true;
            Assert.Equal(DriveVerdict.State.Watch, DriveVerdict.Of(d).Level);
            d.SelfTestFailed = false; d.LastSurfaceBadAreas = 3;
            Assert.Equal(DriveVerdict.State.Watch, DriveVerdict.Of(d).Level);
            d.LastSurfaceBadAreas = 0; d.SmartctlExitStatus = 8;
            Assert.Equal(DriveVerdict.State.Failing, DriveVerdict.Of(d).Level);
        }
    }
}
