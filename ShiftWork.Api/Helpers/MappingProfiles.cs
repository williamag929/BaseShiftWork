using AutoMapper;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Models;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace ShiftWork.Api.Helpers
{
    public class MappingProfiles : Profile
    {
        private static GeoCoordinatesDto ToDto((double Lat, double Lon)? point) =>
            point is { } p ? new GeoCoordinatesDto { Latitude = p.Lat, Longitude = p.Lon } : null;

        public MappingProfiles()
        {
            CreateMap<Area, AreaDto>();
            CreateMap<AreaDto, Area>();
            CreateMap<CostCode, CostCodeDto>();
            CreateMap<CostCodeDto, CostCode>();
            CreateMap<ProcoreConnection, ProcoreConnectionDto>()
                .ForMember(dest => dest.HasClientSecret, opt => opt.MapFrom(src => !string.IsNullOrEmpty(src.ClientSecret)))
                .ForMember(dest => dest.NeedsReconnect, opt => opt.Ignore());
            CreateMap<Company, CompanyDto>();
            CreateMap<CompanyDto, Company>();
            CreateMap<CompanyUser, CompanyUserDto>()
                .ForMember(dest => dest.Uid, opt => opt.MapFrom(src => InviteToken.Mask(src.Uid)));
            CreateMap<CompanyUserDto, CompanyUser>();
            CreateMap<Permission, PermissionDto>();
            CreateMap<PermissionDto, Permission>();
            CreateMap<CompanyUserProfile, CompanyUserProfileDto>();
            CreateMap<CompanyUserProfileDto, CompanyUserProfile>();
            CreateMap<Location, LocationDto>()
                .ForMember(dest => dest.GeoCoordinates, opt => opt.MapFrom(src =>
                    ToDto(GeoUtils.ParseCoordinates(src.GeoCoordinates))));
             CreateMap<LocationDto, Location>()
                .ForMember(dest => dest.GeoCoordinates, opt => opt.MapFrom(src =>
                    src.GeoCoordinates != null ? JsonSerializer.Serialize(src.GeoCoordinates, (JsonSerializerOptions)null) : string.Empty))
                // Server-owned: clients send the whole location back on save, but may never set these.
                .ForMember(dest => dest.NfcTagKey, opt => opt.Ignore())
                .ForMember(dest => dest.NfcLastTappedAt, opt => opt.Ignore());
            CreateMap<Person, PersonDto>()
                .ForMember(dest => dest.Pin, opt => opt.Ignore())
                .ForMember(dest => dest.Password, opt => opt.Ignore());
             CreateMap<PersonDto, Person>();
            // Role.Permissions is an obsolete string field; RoleDto.Permissions is List<string>.
            // Ignore on both sides — permissions are loaded from RolePermission join table.
            CreateMap<Role, RoleDto>()
                .ForMember(dest => dest.Permissions, opt => opt.Ignore());
            CreateMap<RoleDto, Role>()
                .ForMember(dest => dest.Permissions, opt => opt.Ignore());
            CreateMap<Schedule, ScheduleDto>()
                .ForMember(dest => dest.PersonId, opt => opt.MapFrom(src =>
                    src.PersonId == null ? 0 : int.Parse(src.PersonId)));
            CreateMap<ScheduleDto, Schedule>()
                .ForMember(dest => dest.PersonId, opt => opt.MapFrom(src => src.PersonId.ToString()))
                // A shift with no area: there is no area 0 to point at.
                .ForMember(dest => dest.AreaId, opt => opt.MapFrom(src => src.AreaId == 0 ? (int?)null : src.AreaId));
            CreateMap<ScheduleShift, ScheduleShiftDto>();
             CreateMap<ScheduleShiftDto, ScheduleShift>();
            CreateMap<TaskShift, TaskShiftDto>();
            CreateMap<TaskShiftDto, TaskShift>();
            CreateMap<Crew, CrewDto>();
            CreateMap<CrewDto, Crew>();
            CreateMap<ShiftEvent, ShiftEventDto>();
            CreateMap<ShiftEventDto, ShiftEvent>();
            CreateMap<ReplacementRequest, ReplacementRequestDto>();
            CreateMap<Schedule, ScheduleDetailDto>();
            CreateMap<CompanySettings, CompanySettingsDto>()
                .ForMember(dest => dest.PaidTimeOffTypes, opt => opt.MapFrom(src => ShiftWork.Api.Services.PaidTimeOff.Of(src.PaidTimeOffTypes)))
                // The break rule's versions fill these in.
                .ForMember(dest => dest.AutoDeductBreakOnceADay, opt => opt.Ignore())
                .ForMember(dest => dest.AutoDeductBreakMinHours, opt => opt.Ignore())
                .ForMember(dest => dest.AutoDeductBreakFrom, opt => opt.Ignore())
                .ForMember(dest => dest.BreakRule, opt => opt.Ignore());
            CreateMap<CompanySettingsDto, CompanySettings>()
                // Which row, and whose, is what was loaded: never what the request says.
                .ForMember(dest => dest.SettingsId, opt => opt.Ignore())
                .ForMember(dest => dest.CompanyId, opt => opt.Ignore())
                .ForMember(dest => dest.PaidTimeOffTypes, opt =>
                {
                    opt.PreCondition(src => src.PaidTimeOffTypes != null);
                    opt.MapFrom(src => ShiftWork.Api.Services.PaidTimeOff.Store(src.PaidTimeOffTypes!));
                })
                .ForMember(dest => dest.AutoDeductBreakMinutes, opt =>
                {
                    opt.PreCondition(src => src.AutoDeductBreakMinutes.HasValue);
                    opt.MapFrom(src => src.AutoDeductBreakMinutes!.Value);
                })
                .ForMember(dest => dest.ClockReminderMinutes, opt =>
                {
                    opt.PreCondition(src => src.ClockReminderMinutes.HasValue);
                    opt.MapFrom(src => src.ClockReminderMinutes!.Value);
                })
                // The mapper keeps the old day when the new value is null, so it could never be cleared.
                .ForMember(dest => dest.PayPeriodStart, opt => opt.Ignore())
                .AfterMap((src, dest) => dest.PayPeriodStart = src.PayPeriodStart);
            CreateMap<CompanyUserProfile, CompanyUserProfileDto>();
            CreateMap<CompanyUserProfileDto, CompanyUserProfile>();
        }
    }
}