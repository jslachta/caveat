using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Caveat.App.Services;
using Caveat.Core;
using Microsoft.Extensions.Logging;

namespace Caveat.App;

// SingleTask: a share from another app is delivered to the one existing activity (OnNewIntent)
// instead of starting a second copy of the UI inside the sharing app's task.
[Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true, Exported = true, LaunchMode = LaunchMode.SingleTask, ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
[IntentFilter([Intent.ActionSend], Categories = [Intent.CategoryDefault], DataMimeType = "image/*")]
[IntentFilter([Intent.ActionSend], Categories = [Intent.CategoryDefault], DataMimeType = "text/plain")]
public class MainActivity : MauiAppCompatActivity
{
	protected override void OnCreate(Bundle? savedInstanceState)
	{
		base.OnCreate(savedInstanceState);

		// A restored activity gets its original intent again; the share was already handled then.
		if (savedInstanceState is null)
		{
			HandleShare(Intent);
		}
	}

	protected override void OnNewIntent(Intent? intent)
	{
		base.OnNewIntent(intent);
		HandleShare(intent);
	}

	/// <summary>
	/// Reads the shared content right away, while the temporary read grant of the sender is valid.
	/// Needs no storage permission.
	/// </summary>
	private void HandleShare(Intent? intent)
	{
		if (intent?.Action != Intent.ActionSend)
		{
			return;
		}

		var services = IPlatformApplication.Current?.Services;
		var input = services?.GetService<SharedInputSource>();
		if (input is null)
		{
			return;
		}

		try
		{
			var type = intent.Type ?? string.Empty;
			if (type.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
			{
				var uri = intent.ClipData is { ItemCount: > 0 } clip ? clip.GetItemAt(0)?.Uri : null;
				uri ??= OperatingSystem.IsAndroidVersionAtLeast(33)
					? intent.GetParcelableExtra(Intent.ExtraStream, Java.Lang.Class.FromType(typeof(Android.Net.Uri))) as Android.Net.Uri
					: intent.GetParcelableExtra(Intent.ExtraStream) as Android.Net.Uri;
				if (uri is null)
				{
					return;
				}

				using var stream = ContentResolver?.OpenInputStream(uri);
				if (stream is null)
				{
					return;
				}

				var buffer = new MemoryStream();
				stream.CopyTo(buffer);
				buffer.Position = 0;
				input.Offer(new SharedInput.Image(buffer));
			}
			else if (type.StartsWith("text/", StringComparison.OrdinalIgnoreCase))
			{
				var text = intent.GetStringExtra(Intent.ExtraText);
				if (!string.IsNullOrWhiteSpace(text))
				{
					input.Offer(new SharedInput.Text(text));
				}
			}
		}
		catch (Exception ex)
		{
			services?.GetService<ILogger<MainActivity>>()?.LogWarning(ex, "Shared content could not be read.");
		}
	}
}
