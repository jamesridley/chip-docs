using ChipDocs.Api.Documents;
using ChipDocs.Contracts;
using ChipDocs.Core;
using ChipDocs.Core.Entities;

namespace ChipDocs.Tests;

/// <summary>Detection heuristics, fed with text shaped like real documents. No Docker needed.</summary>
public sealed class DatasheetMetadataDetectorTests
{
    private static readonly (string, string)[] NoFamilies = [];

    [Fact]
    public void Reads_an_ai_thinker_module_manual()
    {
        // Shaped like example/rd-03d_multi-target_trajectory_tracking_user_manual.pdf.
        var pdf = Pdf(
            heading: "Rd-03D Multi-Target Trajectory Tracking User Manual",
            "Rd-03D Multi-Target Trajectory Tracking User Manual V1.0.0\nCopyright © 2023 Shenzhen Ai-Thinker Technology Co., Ltd All Rights Reserved Page 1 of 27\nRd-03D Multi-Target Trajectory Tracking\nUser Manual\nVersion V1.0.0\nCopyright ©2023",
            "Rd-03D Multi-Target Trajectory Tracking User Manual V1.0.0\nDocument resume\nVersion Date Develop/revise content\nV1.0.0 2023.9.14 First Edition",
            "Introduction\nThis document describes the Rd-03D high-precision multi-target recognition millimeter-wave sensor. UART baud rate 256000. GPIO12 PA10");

        var detected = DatasheetMetadataDetector.Detect(pdf, "rd-03d_user_manual.pdf", [], NoFamilies);

        Assert.Equal("Rd-03D Multi-Target Trajectory Tracking User Manual", detected.Title);
        Assert.Equal("Rd-03D", detected.PartNumbers[0]);
        Assert.Equal("Ai-Thinker", detected.Manufacturer);
        Assert.Equal("Rd-03", detected.Family);
        Assert.Equal(DocumentType.UserGuide, detected.Type);
        Assert.Equal("V1.0.0", detected.Revision);
        Assert.Null(detected.DocNumber);
        Assert.DoesNotContain("GPIO12", detected.PartNumbers);
        Assert.DoesNotContain("PA10", detected.PartNumbers);
    }

    [Fact]
    public void Reads_an_st_style_datasheet()
    {
        var pdf = Pdf(
            heading: "STM32F405xx STM32F407xx",
            "STM32F405xx STM32F407xx\nArm Cortex-M4 32b MCU+FPU, 210DMIPS, up to 1MB Flash\nDatasheet - production data\nLQFP64 LQFP100 UFBGA176\nTable 1. Device summary STM32F405RG, STM32F407VG, STM32F407IG\nAugust 2020 DS8626 Rev 9 1/203",
            "STM32F407VG uses PA10 and PB12 for USART1. See RM0090 reference manual.\n© 2020 STMicroelectronics – All rights reserved");

        var detected = DatasheetMetadataDetector.Detect(pdf, "stm32f407vg.pdf", [], NoFamilies);

        Assert.Equal(DocumentType.Datasheet, detected.Type);
        Assert.Equal("DS8626", detected.DocNumber);
        Assert.Equal("Rev 9", detected.Revision);
        Assert.Equal("STMicroelectronics", detected.Manufacturer);
        Assert.Contains("STM32F407VG", detected.PartNumbers);
        Assert.Contains(detected.PartNumbers[0], new[] { "STM32F405xx", "STM32F407xx" });
        Assert.Equal("STM32F4", detected.Family);
        Assert.DoesNotContain(detected.PartNumbers, p => p.StartsWith("LQFP") || p is "PA10" or "PB12" or "RM0090" or "DS8626");
    }

    [Fact]
    public void Falls_back_to_the_company_in_the_copyright_line()
    {
        var pdf = Pdf(heading: "QX-200 Datasheet", "QX-200 Datasheet\nCopyright © 2024 Shanghai Acme Widgets Electronics Co., Ltd");

        var detected = DatasheetMetadataDetector.Detect(pdf, "qx200.pdf", [], NoFamilies);

        Assert.Equal("Acme Widgets", detected.Manufacturer);
    }

    [Fact]
    public void Prefers_names_already_in_the_library()
    {
        var pdf = Pdf(heading: "nRF52840 Product Specification", "nRF52840 Product Specification v1.7\nNordic Semiconductor ASA");

        var detected = DatasheetMetadataDetector.Detect(
            pdf, "nrf52840_ps.pdf", ["Nordic Semiconductor"], [("Nordic Semiconductor", "nRF52")]);

        Assert.Equal("nRF52840", detected.PartNumbers[0]);
        Assert.Equal("nRF52", detected.Family);
        Assert.Equal("V1.7", detected.Revision);
    }

    [Fact]
    public void Uses_the_file_name_when_there_is_no_title()
    {
        var pdf = Pdf(heading: null, "");

        var detected = DatasheetMetadataDetector.Detect(pdf, "abc_sensor_notes.pdf", [], NoFamilies);

        Assert.Equal("abc sensor notes", detected.Title);
        Assert.Empty(detected.PartNumbers);
        Assert.Null(detected.Family);
    }

    [Fact]
    public void Contract_vocabularies_match_the_enums()
    {
        Assert.Equal(Enum.GetNames<DocumentType>(), Vocabulary.DocumentTypes);
        Assert.Equal(Enum.GetNames<ChipLifecycle>(), Vocabulary.Lifecycles);
    }

    private static PdfExtraction Pdf(string? heading, params string[] pages) =>
        new(pages.Length, null, heading, pages.Select((text, i) => new PageText(i + 1, text)).ToList());
}
