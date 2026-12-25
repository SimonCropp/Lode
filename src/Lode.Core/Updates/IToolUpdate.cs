/// <summary>
/// The update of Lode, installed as a dotnet tool, on the system it runs on: what
/// <see cref="Updates"/> needs of it, whichever shell does it.
/// </summary>
interface IToolUpdate
{
    /// <summary>
    /// Where the shell writes how the update went, for the Lode it starts to say.
    /// </summary>
    string Outcome { get; }

    /// <summary>
    /// Starts the shell and returns. Exiting is the caller's, and has to be: the shell waits
    /// for this process to go before it updates.
    /// </summary>
    void Start();
}
