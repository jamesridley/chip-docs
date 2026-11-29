using System.Net;
using System.Net.Http.Json;
using ChipDocs.Contracts.Chips;
using ChipDocs.Tests.Infrastructure;

namespace ChipDocs.Tests;

[Collection(ApiCollection.Name)]
public sealed class ChipEndpointsTests(ApiFixture fixture)
{
    private readonly HttpClient _client = fixture.Factory.CreateClient();

    [Fact]
    public async Task Created_chip_is_found_by_part_of_its_part_number()
    {
        var response = await _client.PostAsJsonAsync("/api/chips",
            new CreateChipRequest("STMicroelectronics", "STM32F4", "stm32f407vgt6", "LQFP100", "Active"));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await response.Content.ReadFromJsonAsync<ChipDetails>();
        Assert.NotNull(created);
        Assert.Equal("STM32F407VGT6", created.PartNumber);
        Assert.Equal("Active", created.Lifecycle);

        var found = await _client.GetFromJsonAsync<List<ChipListItem>>("/api/chips?search=f407");
        var item = Assert.Single(found!, c => c.Id == created.Id);
        Assert.Equal("STMicroelectronics", item.Manufacturer);
        Assert.Equal("STM32F4", item.Family);

        var details = await _client.GetFromJsonAsync<ChipDetails>($"/api/chips/{created.Id}");
        Assert.Equal("LQFP100", details!.Package);
    }

    [Fact]
    public async Task Existing_manufacturer_is_reused_regardless_of_case()
    {
        await _client.PostAsJsonAsync("/api/chips", new CreateChipRequest("Nordic Semiconductor", "nRF52", "NRF52832-QFAA"));
        var second = await _client.PostAsJsonAsync("/api/chips", new CreateChipRequest("nordic semiconductor", "NRF52", "NRF52833-QIAA"));

        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        var chip = await second.Content.ReadFromJsonAsync<ChipDetails>();
        Assert.Equal("Nordic Semiconductor", chip!.Manufacturer);
        Assert.Equal("nRF52", chip.Family);
    }

    [Fact]
    public async Task Duplicate_part_number_is_rejected()
    {
        var request = new CreateChipRequest("Nordic Semiconductor", "nRF52", "NRF52840-QIAA");

        var first = await _client.PostAsJsonAsync("/api/chips", request);
        var second = await _client.PostAsJsonAsync("/api/chips", request with { PartNumber = "nrf52840-qiaa" });

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
    }

    [Fact]
    public async Task Unknown_lifecycle_is_a_validation_error()
    {
        var response = await _client.PostAsJsonAsync("/api/chips",
            new CreateChipRequest("Microchip", "SAMD21", "ATSAMD21G18A-AU", Lifecycle: "Obsolete-ish"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Missing_chip_returns_404()
    {
        var response = await _client.GetAsync($"/api/chips/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
