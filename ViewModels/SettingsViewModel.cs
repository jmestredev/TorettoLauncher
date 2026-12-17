using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TorettoLauncher.Models;
using TorettoLauncher.Services;

namespace TorettoLauncher.ViewModels;

public partial class SettingsViewModel : ViewModelBase
{
    private readonly AppState _state;

    [ObservableProperty]
    public partial string NewAccountName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string? ErrorMessage { get; set; }

    public bool HasError => !string.IsNullOrEmpty(ErrorMessage);

    public ObservableCollection<OfflineAccount> Accounts => _state.Accounts;

    public string ActiveAccountLabel => _state.CurrentAccount?.Name ?? "Ninguna";

    public bool HasCurrentAccount => _state.CurrentAccount is not null;

    public bool HasAccounts => _state.Accounts.Count > 0;

    public bool HasNoAccounts => !HasAccounts;

    public SettingsViewModel(AppState state)
    {
        _state = state;
        _state.PropertyChanged += OnStateChanged;
        _state.Accounts.CollectionChanged += OnAccountsChanged;
    }

    partial void OnErrorMessageChanged(string? value)
    {
        OnPropertyChanged(nameof(HasError));
    }

    private void OnStateChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AppState.CurrentAccount))
        {
            OnPropertyChanged(nameof(ActiveAccountLabel));
            OnPropertyChanged(nameof(HasCurrentAccount));
        }
    }

    private void OnAccountsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        OnPropertyChanged(nameof(HasAccounts));
        OnPropertyChanged(nameof(HasNoAccounts));
        OnPropertyChanged(nameof(HasCurrentAccount));
    }

    [RelayCommand]
    private void AddOfflineAccount()
    {
        var name = NewAccountName?.Trim() ?? string.Empty;

        if (!AppState.IsValidUsername(name))
        {
            ErrorMessage = "El nombre debe tener entre 3 y 16 caracteres y usar solo letras, números o guion bajo.";
            return;
        }

        if (_state.NameIsTaken(name))
        {
            ErrorMessage = "Ya existe una cuenta con ese nombre.";
            return;
        }

        var account = _state.AddOfflineAccount(name);
        if (account is null)
        {
            ErrorMessage = "No se pudo crear la cuenta.";
            return;
        }

        NewAccountName = string.Empty;
        ErrorMessage = null;
    }

    [RelayCommand]
    private void SelectAccount(OfflineAccount? account)
    {
        if (account is not null)
        {
            _state.CurrentAccount = account;
        }
    }

    [RelayCommand]
    private void RemoveCurrentAccount()
    {
        if (_state.CurrentAccount is { } account)
        {
            _state.RemoveAccount(account);
        }
    }
}
