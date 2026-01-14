#!/usr/bin/dotnet run
#:package System.CommandLine@2.0.0-beta4.22272.1

using System.CommandLine;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

// Create HTTP client with default settings
using var httpClient = new HttpClient();

// Define command-line arguments and options
var methodArgument = new Argument<string>(
    name: "method",
    description: "HTTP method (GET, POST, PUT, PATCH, DELETE, HEAD, OPTIONS)");

var urlArgument = new Argument<string>(
    name: "url",
    description: "The URL to send the request to");

var headerOption = new Option<string[]>(
    aliases: ["--header", "-H"],
    description: "HTTP headers in 'Name: Value' format (can be specified multiple times)")
{
    AllowMultipleArgumentsPerToken = true
};

var bodyOption = new Option<string?>(
    aliases: ["--body", "-b"],
    description: "Request body (JSON string)");

var bodyFileOption = new Option<FileInfo?>(
    aliases: ["--body-file", "-f"],
    description: "Read request body from a file");

var timeoutOption = new Option<int>(
    aliases: ["--timeout", "-t"],
    getDefaultValue: () => 30,
    description: "Request timeout in seconds");

var outputOption = new Option<FileInfo?>(
    aliases: ["--output", "-o"],
    description: "Save response body to a file");

var verboseOption = new Option<bool>(
    aliases: ["--verbose", "-v"],
    getDefaultValue: () => false,
    description: "Show detailed request/response information");

// Build the root command
var rootCommand = new RootCommand("REST HTTP Caller - Make HTTP requests from the command line")
{
    methodArgument,
    urlArgument,
    headerOption,
    bodyOption,
    bodyFileOption,
    timeoutOption,
    outputOption,
    verboseOption
};

rootCommand.SetHandler(async (method, url, headers, body, bodyFile, timeout, outputFile, verbose) =>
{
    await ExecuteRequest(method, url, headers, body, bodyFile, timeout, outputFile, verbose);
}, methodArgument, urlArgument, headerOption, bodyOption, bodyFileOption, timeoutOption, outputOption, verboseOption);

return await rootCommand.InvokeAsync(args);

async Task ExecuteRequest(
    string method,
    string url,
    string[] headers,
    string? body,
    FileInfo? bodyFile,
    int timeout,
    FileInfo? outputFile,
    bool verbose)
{
    try
    {
        // Validate HTTP method
        var httpMethod = method.ToUpperInvariant() switch
        {
            "GET" => HttpMethod.Get,
            "POST" => HttpMethod.Post,
            "PUT" => HttpMethod.Put,
            "PATCH" => HttpMethod.Patch,
            "DELETE" => HttpMethod.Delete,
            "HEAD" => HttpMethod.Head,
            "OPTIONS" => HttpMethod.Options,
            _ => throw new ArgumentException($"Unsupported HTTP method: {method}")
        };

        // Validate URL
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            Console.Error.WriteLine($"Error: Invalid URL '{url}'");
            Environment.Exit(1);
        }

        // Set timeout
        httpClient.Timeout = TimeSpan.FromSeconds(timeout);

        // Create request
        using var request = new HttpRequestMessage(httpMethod, uri);

        // Add headers
        foreach (var header in headers ?? [])
        {
            var colonIndex = header.IndexOf(':');
            if (colonIndex <= 0)
            {
                Console.Error.WriteLine($"Warning: Invalid header format '{header}'. Expected 'Name: Value'");
                continue;
            }

            var headerName = header[..colonIndex].Trim();
            var headerValue = header[(colonIndex + 1)..].Trim();

            // Handle content headers separately
            if (headerName.Equals("Content-Type", StringComparison.OrdinalIgnoreCase))
            {
                // Content-Type will be set with the content
                continue;
            }

            request.Headers.TryAddWithoutValidation(headerName, headerValue);
        }

        // Add default User-Agent
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("HttpCaller", "1.0"));

        // Get request body
        string? requestBody = null;
        if (bodyFile != null && bodyFile.Exists)
        {
            requestBody = await File.ReadAllTextAsync(bodyFile.FullName);
        }
        else if (!string.IsNullOrEmpty(body))
        {
            requestBody = body;
        }

        // Set content if body is provided
        if (!string.IsNullOrEmpty(requestBody))
        {
            var contentType = "application/json"; // Default
            foreach (var header in headers ?? [])
            {
                var colonIndex = header.IndexOf(':');
                if (colonIndex > 0)
                {
                    var headerName = header[..colonIndex].Trim();
                    if (headerName.Equals("Content-Type", StringComparison.OrdinalIgnoreCase))
                    {
                        contentType = header[(colonIndex + 1)..].Trim();
                        break;
                    }
                }
            }
            request.Content = new StringContent(requestBody, Encoding.UTF8, contentType);
        }

        // Print request details in verbose mode
        if (verbose)
        {
            Console.WriteLine("=== HTTP Request ===");
            Console.WriteLine($"Method: {httpMethod}");
            Console.WriteLine($"URL: {uri}");
            Console.WriteLine("Headers:");
            foreach (var header in request.Headers)
            {
                var value = header.Key.Contains("Authorization", StringComparison.OrdinalIgnoreCase)
                    ? "***" // Mask sensitive headers
                    : string.Join(", ", header.Value);
                Console.WriteLine($"  {header.Key}: {value}");
            }
            if (request.Content != null)
            {
                foreach (var header in request.Content.Headers)
                {
                    Console.WriteLine($"  {header.Key}: {string.Join(", ", header.Value)}");
                }
            }
            if (!string.IsNullOrEmpty(requestBody))
            {
                Console.WriteLine($"Body:\n{FormatJson(requestBody)}");
            }
            Console.WriteLine();
        }

        // Send request
        using var response = await httpClient.SendAsync(request);

        // Print response
        Console.WriteLine("=== HTTP Response ===");
        Console.WriteLine($"Status: {(int)response.StatusCode} {response.ReasonPhrase}");

        if (verbose)
        {
            Console.WriteLine("Headers:");
            foreach (var header in response.Headers)
            {
                Console.WriteLine($"  {header.Key}: {string.Join(", ", header.Value)}");
            }
            foreach (var header in response.Content.Headers)
            {
                Console.WriteLine($"  {header.Key}: {string.Join(", ", header.Value)}");
            }
        }

        // Read and output response body
        var responseBody = await response.Content.ReadAsStringAsync();
        
        if (!string.IsNullOrWhiteSpace(responseBody))
        {
            Console.WriteLine($"\nBody:\n{FormatJson(responseBody)}");
        }

        // Save to file if specified
        if (outputFile != null)
        {
            await File.WriteAllTextAsync(outputFile.FullName, responseBody);
            Console.WriteLine($"\nResponse saved to: {outputFile.FullName}");
        }

        // Exit with error code for non-success status
        if (!response.IsSuccessStatusCode)
        {
            Environment.Exit((int)response.StatusCode >= 500 ? 2 : 1);
        }
    }
    catch (HttpRequestException ex)
    {
        Console.Error.WriteLine($"HTTP Error: {ex.Message}");
        Environment.Exit(1);
    }
    catch (TaskCanceledException)
    {
        Console.Error.WriteLine($"Error: Request timed out after {timeout} seconds");
        Environment.Exit(1);
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine($"Error: {ex.Message}");
        Environment.Exit(1);
    }
}

string FormatJson(string json)
{
    try
    {
        using var doc = JsonDocument.Parse(json);
        using var stream = new MemoryStream();
        using var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true });
        doc.RootElement.WriteTo(writer);
        writer.Flush();
        return Encoding.UTF8.GetString(stream.ToArray());
    }
    catch
    {
        // If not valid JSON, return as-is
        return json;
    }
}
