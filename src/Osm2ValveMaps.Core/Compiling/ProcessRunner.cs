using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace Osm2ValveMaps.Core;

/// <summary>Default <see cref="IProcessRunner"/> backed by <see cref="Process"/>.</summary>
internal sealed class SystemProcessRunner : IProcessRunner
{
	public ProcessRunResult Run(string executablePath, IReadOnlyList<string> arguments, string workingDirectory, CancellationToken ct)
	{
		ct.ThrowIfCancellationRequested();

		ProcessStartInfo startInfo = new()
		{
			FileName = executablePath,
			WorkingDirectory = workingDirectory,
			UseShellExecute = false,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			CreateNoWindow = true,
		};
		foreach (string argument in arguments)
		{
			startInfo.ArgumentList.Add(argument);
		}

		using Process process = new() { StartInfo = startInfo };
		StringBuilder output = new();
		object gate = new();
		DataReceivedEventHandler append = (_, e) =>
		{
			if (e.Data is null)
			{
				return;
			}

			lock (gate)
			{
				if (output.Length > 0)
				{
					output.Append('\n');
				}

				output.Append(e.Data);
			}
		};
		process.OutputDataReceived += append;
		process.ErrorDataReceived += append;

		try
		{
			if (!process.Start())
			{
				return new ProcessRunResult(-1, $"Failed to start '{executablePath}'.", Started: false);
			}
		}
		catch (Exception exception) when (exception is Win32Exception or InvalidOperationException or IOException)
		{
			return new ProcessRunResult(-1, exception.Message, Started: false);
		}

		process.BeginOutputReadLine();
		process.BeginErrorReadLine();

		using CancellationTokenRegistration registration = ct.Register(() =>
		{
			try
			{
				if (!process.HasExited)
				{
					process.Kill(entireProcessTree: true);
				}
			}
			catch (InvalidOperationException)
			{
				// Process already exited.
			}
			catch (Win32Exception)
			{
				// Process exited between the check and the kill.
			}
		});

		process.WaitForExit();
		// Wait for the asynchronous output handlers to finish flushing.
		process.WaitForExit();
		ct.ThrowIfCancellationRequested();

		string captured;
		lock (gate)
		{
			captured = output.ToString();
		}

		return new ProcessRunResult(process.ExitCode, captured);
	}
}
