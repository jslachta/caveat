using Caveat.App.Services;
using Caveat.App.ViewModels;
using Caveat.App.Views;
using Caveat.Core;
using Microsoft.Extensions.Logging;
using TesseractOcrMaui;

namespace Caveat.App;

public static class MauiProgram
{
	public static MauiApp CreateMauiApp()
	{
		var builder = MauiApp.CreateBuilder();
		builder
			.UseMauiApp<App>()
			.ConfigureFonts(fonts =>
			{
				fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
				fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
			});

		RegisterServices(builder.Services);

#if DEBUG
		builder.Logging.AddDebug();
#endif

		return builder.Build();
	}

	// Single place for DI registrations. Swapping a classifier must stay a change here and nowhere else.
	private static void RegisterServices(IServiceCollection services)
	{
		services.AddSingleton<AppShell>();
		services.AddTransient<HomePage>();
		services.AddTransient<HomeViewModel>();
		services.AddTransient<BlockSelectionPage>();
		services.AddTransient<BlockSelectionViewModel>();
		services.AddTransient<ResultPage>();
		services.AddTransient<ResultViewModel>();

		// Input: one queue fed by the home screen and by the platform share target.
		services.AddSingleton<SharedInputSource>();
		services.AddSingleton<ISharedInputSource>(sp => sp.GetRequiredService<SharedInputSource>());

		// Extraction: image -> ExtractedPost or ExtractionFailure.
		services.AddTesseractOcr(files =>
		{
			// Must match the MauiAsset logical names in Caveat.App.csproj.
			files.AddFile("eng.traineddata");
			files.AddFile("ces.traineddata");
		});
		services.AddSingleton<IOcrEngine, TesseractOcrEngine>();
		services.AddSingleton(ExtractionThresholds.Default);
		services.AddSingleton<IPostExtractor, HeuristicPostExtractor>();

		// Evaluation: ExtractedPost -> findings. Swapping or adding a classifier is a change of these lines only:
		// for example services.AddSingleton<IClassifier, RuleBasedClassifier>() runs without any model.
		services.AddSingleton<EncoderAssets>();
		services.AddSingleton(sp =>
		{
			var assets = sp.GetRequiredService<EncoderAssets>();
			return new EncoderHeadsClassifier(
				assets.ResolveAsync, path => new XlmRobertaTokenizer(path), assets.Heads, EncoderAssets.Describe, EncoderHeadsOptions.Default);
		});
		services.AddSingleton<IClassifier>(sp => sp.GetRequiredService<EncoderHeadsClassifier>());
		services.AddSingleton(sp =>
		{
			var classifier = sp.GetRequiredService<EncoderHeadsClassifier>();
			return new ClassifierRuntime(classifier.WarmUpAsync, () => classifier.LastTimings is { } t
				? FormattableString.Invariant(
					$"load {t.LoadSeconds:F2} s | {t.Sentences} sent {t.Tokens} tok | {t.EvaluateSeconds * 1000:F0} ms | {t.Threads} thr")
				: null);
		});

		services.AddSingleton<PostEvaluator>();
	}
}
