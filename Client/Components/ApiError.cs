namespace Client.Components;

/// <summary>Turns a failed API response into a message an administrator can act on.</summary>
public static class ApiError
{
    public static async Task<string> ReadAsync(HttpResponseMessage response)
    {
        var body = (await response.Content.ReadAsStringAsync()).Trim();
        var status = $"Permintaan gagal (HTTP {(int)response.StatusCode}).";
        return body.Length is > 0 and <= 500 ? $"{status} {body}" : status;
    }
}
