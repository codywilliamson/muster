namespace Muster.Sessions.Grok;

// how reading one grok file went. busy is transient (locked, vanished mid-read) and retried next poll, broken is not
enum GrokFileRead
{
    Ok,
    Busy,
    Broken,
}
