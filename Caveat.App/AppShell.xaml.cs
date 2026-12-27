using Caveat.App.Views;
using Caveat.Core;
using Microsoft.Extensions.Logging;

namespace Caveat.App;

public partial class AppShell : Shell
{
	private readonly ISharedInputSource _input;
	private readonly ILogger<AppShell> _logger;
	private bool _isRouting;

	public AppShell(ISharedInputSource input, ILogger<AppShell> logger)
	{
		InitializeComponent();
		_input = input;
		_logger = logger;

		Routing.RegisterRoute(Routes.Blocks, typeof(BlockSelectionPage));
		Routing.RegisterRoute(Routes.Result, typeof(ResultPage));

		// Inputs come from the home screen and from the platform share target, possibly before the UI exists.
		_input.InputAvailable += (_, _) => Dispatcher.Dispatch(() => _ = RoutePendingInputsAsync());
		Loaded += (_, _) => _ = RoutePendingInputsAsync();
	}

	/// <summary>Image → block selection. Text → straight to the result, without OCR and without selection.</summary>
	private async Task RoutePendingInputsAsync()
	{
		if (_isRouting || !IsLoaded)
		{
			return;
		}

		_isRouting = true;
		try
		{
			while (await _input.TakeAsync(CancellationToken.None) is { } input)
			{
				await Navigation.PopToRootAsync(animated: false);

				switch (input)
				{
					case SharedInput.Image image:
						using (image.Content)
						using (var buffer = new MemoryStream())
						{
							await image.Content.CopyToAsync(buffer);
							await GoToAsync(Routes.Blocks, new ShellNavigationQueryParameters
							{
								[Routes.ImageKey] = buffer.ToArray(),
							});
						}

						break;

					case SharedInput.Text text when !string.IsNullOrWhiteSpace(text.Content):
						await GoToAsync(Routes.Result, new ShellNavigationQueryParameters
						{
							[Routes.PostKey] = PostComposer.FromText(text.Content),
						});
						break;
				}
			}
		}
		catch (Exception ex)
		{
			_logger.LogError(ex, "Routing a shared input failed.");
		}
		finally
		{
			_isRouting = false;
		}
	}
}
