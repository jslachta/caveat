using System.Collections.ObjectModel;
using System.Windows.Input;
using Caveat.App.Localization;
using Caveat.App.Services;
using Caveat.Core;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace Caveat.App.ViewModels;

public enum ResultState { Evaluating, Findings, NoFindings, Failed, ModelMissing }

/// <summary>One finding in the list under the text. Name and explanation come from the classifier descriptor.</summary>
public partial class FindingItem(int number, EvaluatedFinding evaluated, ICommand selectCommand) : ObservableObject
{
    public int Number { get; } = number;

    public Finding Finding { get; } = evaluated.Finding;

    public string Name { get; } = evaluated.Type.Name.ForUi();

    public string Explanation { get; } = evaluated.Type.Explanation.ForUi();

    public ICommand SelectCommand { get; } = selectCommand;

    [ObservableProperty]
    public partial bool IsSelected { get; set; }
}

/// <summary>
/// A sentence just below the threshold. It says how near in words: the score is not a probability, so a number would
/// look more certain than it is.
/// </summary>
public sealed class NearMissItem(EvaluatedNearMiss miss, ExtractedPost post)
{
    /// <summary>Half of the margin within which the classifier reports near misses.</summary>
    private const float VeryNear = 0.05f;

    public string Passage { get; } = post.Blocks[miss.Finding.BlockIndex].Text.Substring(miss.Finding.Start, miss.Finding.Length);

    public string Name { get; } = miss.Type.Name.ForUi();

    public string Nearness { get; } = miss.Distance <= VeryNear ? AppText.Get("NearMissVeryNear") : AppText.Get("NearMissNear");
}

public partial class ResultViewModel(
    PostEvaluator evaluator,
    ClassifierRuntime runtime,
    ExtractionThresholds thresholds,
    ILogger<ResultViewModel> logger) : ObservableObject, IQueryAttributable
{
    private CancellationTokenSource? _evaluation;

    /// <summary>Timing line shown only in developer builds; empty otherwise.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDiagnostics))]
    public partial string Diagnostics { get; set; } = string.Empty;

    public bool HasDiagnostics => Diagnostics.Length > 0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEvaluating), nameof(HasFindings), nameof(HasNoFindings), nameof(HasFailed), nameof(IsModelMissing), nameof(IsEvaluated))]
    public partial ResultState State { get; set; }

    /// <summary>The post being evaluated: picked blocks joined together, or the pasted text.</summary>
    [ObservableProperty]
    public partial ExtractedPost? Post { get; set; }

    /// <summary>Findings in the order of their position in the text, numbered from 1.</summary>
    public ObservableCollection<FindingItem> Findings { get; } = [];

    /// <summary>Sentences just below a threshold. Empty until the user asks for them.</summary>
    public ObservableCollection<NearMissItem> NearMisses { get; } = [];

    /// <summary>Hidden at first, so that they do not influence how the reader sees the post.</summary>
    [ObservableProperty]
    public partial bool AreNearMissesVisible { get; set; }

    [ObservableProperty]
    public partial bool HasNoNearMisses { get; set; }

    /// <summary>Only for posts that came from an image.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasImage))]
    public partial ImageSource? OriginalImage { get; set; }

    [ObservableProperty]
    public partial bool IsOriginalVisible { get; set; }

    public bool IsEvaluating => State == ResultState.Evaluating;

    public bool HasFindings => State == ResultState.Findings;

    public bool HasNoFindings => State == ResultState.NoFindings;

    public bool HasFailed => State == ResultState.Failed;

    public bool IsModelMissing => State == ResultState.ModelMissing;

    public bool IsEvaluated => HasFindings || HasNoFindings;

    public bool HasImage => OriginalImage is not null;

    public float UncertainWordConfidence => thresholds.UncertainWordConfidence;

    /// <summary>Raised when the highlighted text has to be drawn again (findings arrived, selection changed).</summary>
    public event EventHandler? HighlightsChanged;

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (query.TryGetValue(Routes.ImageKey, out var image) && image is byte[] bytes)
        {
            OriginalImage = ImageSource.FromStream(() => new MemoryStream(bytes));
        }

        if (query.TryGetValue(Routes.PostKey, out var post) && post is ExtractedPost extracted)
        {
            _ = EvaluateAsync(extracted);
        }
    }

    [RelayCommand]
    private void SelectFinding(FindingItem item)
    {
        // Tapping the selected finding again clears the emphasis.
        var select = !item.IsSelected;
        foreach (var finding in Findings)
        {
            finding.IsSelected = select && ReferenceEquals(finding, item);
        }

        HighlightsChanged?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void ToggleOriginal() => IsOriginalVisible = !IsOriginalVisible;

    [RelayCommand]
    private async Task ToggleNearMissesAsync()
    {
        if (AreNearMissesVisible || Post is not { } post || _evaluation is not { } evaluation)
        {
            AreNearMissesVisible = false;
            return;
        }

        try
        {
            var misses = await Task.Run(() => evaluator.NearMissesAsync(post, evaluation.Token));
            NearMisses.Clear();
            foreach (var miss in misses)
            {
                NearMisses.Add(new NearMissItem(miss, post));
            }

            HasNoNearMisses = NearMisses.Count == 0;
            AreNearMissesVisible = true;
        }
        catch (OperationCanceledException)
        {
            // The user left the screen.
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Near misses failed.");
            State = ResultState.Failed;
        }
    }

    /// <summary>Stops a running evaluation; called when the user leaves the screen.</summary>
    public void Cancel() => _evaluation?.Cancel();

    private async Task EvaluateAsync(ExtractedPost post)
    {
        _evaluation?.Cancel();
        var evaluation = _evaluation = new CancellationTokenSource();

        Findings.Clear();
        NearMisses.Clear();
        AreNearMissesVisible = false;
        Post = post;
        Diagnostics = string.Empty;
        State = ResultState.Evaluating;
        HighlightsChanged?.Invoke(this, EventArgs.Empty);

        try
        {
            var evaluated = await Task.Run(() => evaluator.EvaluateAsync(post, evaluation.Token));
#if DEBUG
            // Developer builds only: where the time went, for the manual speed measurements.
            Diagnostics = runtime.Diagnostics() ?? string.Empty;
#endif
            for (var i = 0; i < evaluated.Count; i++)
            {
                Findings.Add(new FindingItem(i + 1, evaluated[i], SelectFindingCommand));
            }

            // No findings is a neutral outcome, never a statement that the post is trustworthy.
            State = Findings.Count > 0 ? ResultState.Findings : ResultState.NoFindings;
        }
        catch (OperationCanceledException)
        {
            // The user left the screen or started another evaluation.
            return;
        }
        catch (ModelNotReadyException)
        {
            State = ResultState.ModelMissing;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Evaluation failed.");
            State = ResultState.Failed;
        }

        HighlightsChanged?.Invoke(this, EventArgs.Empty);
    }
}
