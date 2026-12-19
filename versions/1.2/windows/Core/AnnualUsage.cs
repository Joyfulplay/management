namespace TimeFlow.Core;

public sealed class AnnualUsage(Profile app)
{
    readonly HashSet<string> sessions=[];
    readonly HashSet<DateOnly> days=[];
    public Profile App {get;}=app;
    public int Count=>sessions.Count;
    public int Days=>days.Count;
    public double Seconds {get;private set;}
    public DateTimeOffset Last {get;private set;}
    public double[] Months {get;}=new double[12];
    public double[] Weekdays {get;}=new double[7];
    public double[] Periods {get;}=new double[6];

    // History splits at local midnight but keeps the original session ID.
    internal void Add(Interval row)
    {
        var start=row.Start.LocalDateTime;
        sessions.Add(row.Id);
        days.Add(DateOnly.FromDateTime(start));
        Seconds+=row.Seconds;
        if(row.End>Last)Last=row.End;
        Months[start.Month-1]+=row.Seconds;
        Weekdays[((int)start.DayOfWeek+6)%7]+=row.Seconds;
        var cursor=row.Start;
        while(cursor<row.End)
        {
            var local=cursor.LocalDateTime;
            int slot=local.Hour/4;
            DateTimeOffset boundary=local.Date.AddHours((slot+1)*4);
            var end=boundary>cursor && boundary<row.End?boundary:row.End;
            Periods[slot]+=(end-cursor).TotalSeconds;
            cursor=end;
        }
    }
}
