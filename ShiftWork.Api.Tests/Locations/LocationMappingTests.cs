using AutoMapper;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Helpers;
using ShiftWork.Api.Models;
using Xunit;

namespace ShiftWork.Api.Tests.Locations;

public class LocationMappingTests
{
    private readonly IMapper _mapper = new MapperConfiguration(c => c.AddProfile<MappingProfiles>()).CreateMapper();

    [Theory]
    [InlineData("0,0", 0, 0)] // the sample site of a new company
    [InlineData("40.7,-74", 40.7, -74)]
    [InlineData("{\"Latitude\":40.7,\"Longitude\":-74}", 40.7, -74)]
    public void Coordinates_InBothStoredShapes_AreRead(string stored, double lat, double lon)
    {
        var dto = _mapper.Map<LocationDto>(new Location { GeoCoordinates = stored });
        Assert.Equal((lat, lon), (dto.GeoCoordinates!.Latitude, dto.GeoCoordinates.Longitude));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("somewhere")]
    public void Coordinates_ThatAreNot_AreNull(string? stored) =>
        Assert.Null(_mapper.Map<LocationDto>(new Location { GeoCoordinates = stored }).GeoCoordinates);

    // A site can be added before anybody has its point; the column takes no null.
    [Fact]
    public void ASiteWithoutItsPoint_IsStoredAsEmptyText() =>
        Assert.Equal("", _mapper.Map<Location>(new LocationDto { GeoCoordinates = null }).GeoCoordinates);
}
