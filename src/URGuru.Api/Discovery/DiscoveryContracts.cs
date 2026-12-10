using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace URGuru.Api.Discovery;

public sealed record Page<T>(IReadOnlyList<T> Items, int PageNumber, int PageSize, int TotalCount);
public sealed record PublicSubject(Guid Id, string Code, string Name);
public sealed record PublicSchedule([property: JsonConverter(typeof(JsonStringEnumConverter))] DayOfWeek Day,
    TimeOnly StartTime, TimeOnly EndTime, string TimeZoneId);
public sealed record PublicClass(Guid Id, string Title, int Grade, string Medium,
    IReadOnlyList<PublicSubject> Subjects, IReadOnlyList<PublicSchedule> Schedules,
    decimal? HourlyFeeLkr, bool HasDemo);
public sealed record TeacherSummary(Guid Id, string DisplayName, string Headline,
    IReadOnlyList<PublicSubject> Subjects, IReadOnlyList<string> Mediums,
    IReadOnlyList<PublicClass> Classes);
public sealed record TeacherDetail(Guid Id, string DisplayName, string Headline, string Biography,
    IReadOnlyList<PublicClass> Classes);
