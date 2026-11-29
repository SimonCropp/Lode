/// <summary>
/// A user name and password, or token, as git signs in to a site with them.
/// </summary>
sealed record GitCredential(string Username, string Password)
{
    /// <summary>
    /// What an Authorization header holds to sign in as git does: Basic, the name and password
    /// together.
    /// </summary>
    public string Basic =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes($"{Username}:{Password}"));

    // Never the password, should one be written out by mistake.
    public override string ToString() =>
        $"{Username}:***";
}