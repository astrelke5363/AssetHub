using System.Data;
using Dapper;

namespace AssetHub.Infrastructure.Persistence;

/*
 * Dapper maps CLR types to "DbType" by convention; anything it does not recongize
 * needs a handler. Registered once at startup.
 */
internal static class DapperTypeHandlers
{
    private static bool _registered;
    private static readonly Lock Gate = new();

    public static void Register()
    {
        lock (Gate)
        {
            if (_registered) return;

            /*
             * Without this, a Dateonly parameter binds as a string and SQL Server does the 
             * conversion - which silently depends on the server's date format.
             */
            SqlMapper.AddTypeHandler(new DateOnlyTypeHandler());
            SqlMapper.AddTypeHandler(new TimeOnlyTypeHandler());

            /*
             * Column names are PascalCase and so are the properties, so the dault matching
             * works; turning this off avoids Dapper's underscore fallback masking.
             */
            DefaultTypeMap.MatchNamesWithUnderscores = false;

            _registered = true;
        }
    }
}

//Maps DateOnly to SQL Server's "date" type
internal sealed class DateOnlyTypeHandler : SqlMapper.TypeHandler<DateOnly>
{
    public override void SetValue(IDbDataParameter parameter, DateOnly value)
    {
        parameter.Value = value.ToDateTime(TimeOnly.MinValue);
        parameter.DbType = DbType.Date;
    }

    public override DateOnly Parse(object value) => value switch
    {
        DateTime dateTime => DateOnly.FromDateTime(dateTime),
        DateOnly dateOnly => dateOnly,
        string text => DateOnly.Parse(text),
        _ => throw new DataException($"Cannot convert {value.GetType()} to DateOnly")
    };
}

//Maps TimeOnly to SQL Server's "time" type
internal sealed class TimeOnlyTypeHandler : SqlMapper.TypeHandler<TimeOnly>
{
    public override void SetValue(IDbDataParameter parameter, TimeOnly value)
    {
        parameter.Value = value.ToTimeSpan();
        parameter.DbType = DbType.Time;
    }
    public override TimeOnly Parse(object value) => value switch
    {
        TimeSpan span => TimeOnly.FromTimeSpan(span),
        DateTime dateTime => TimeOnly.FromDateTime(dateTime),
        TimeOnly timeOnly => timeOnly,
        string text => TimeOnly.Parse(text),
        _ => throw new DataException($"Cannot convert {value.GetType()} to TimeOnly")
    };
}
