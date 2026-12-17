using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using TorettoLauncher.Models;

namespace TorettoLauncher.Services;

public sealed class AppState : ObservableObject
{
    private sealed class AccountFile
    {
        public List<OfflineAccount> Accounts { get; set; } = [];
        public string? SelectedUuid { get; set; }
    }

    private readonly string _accountsPath;
    private bool _loading;
    private OfflineAccount? _currentAccount;

    public ObservableCollection<OfflineAccount> Accounts { get; } = [];

    public OfflineAccount? CurrentAccount
    {
        get => _currentAccount;
        set
        {
            if (SetProperty(ref _currentAccount, value) && !_loading)
            {
                Save();
            }
        }
    }

    public string DataDirectory { get; }

    public AppState()
    {
        DataDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "TorettoLauncher");
        _accountsPath = Path.Combine(DataDirectory, "accounts.json");
        Load();
    }

    public static bool IsValidUsername(string? username)
    {
        if (string.IsNullOrWhiteSpace(username))
        {
            return false;
        }

        var value = username.Trim();
        return value.Length is >= 3 and <= 16 &&
               value.All(c => char.IsAsciiLetterOrDigit(c) || c == '_');
    }

    public bool NameIsTaken(string username)
    {
        return Accounts.Any(a => string.Equals(a.Name, username.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    public OfflineAccount? AddOfflineAccount(string username)
    {
        var name = username.Trim();
        if (!IsValidUsername(name) || NameIsTaken(name))
        {
            return null;
        }

        var account = new OfflineAccount
        {
            Name = name,
            Uuid = CreateOfflineUuid(name),
        };

        Accounts.Add(account);
        CurrentAccount = account;
        // Ensure the collection is persisted even if the current account did not change.
        Save();
        return account;
    }

    public void RemoveAccount(OfflineAccount account)
    {
        if (!Accounts.Remove(account))
        {
            return;
        }

        if (ReferenceEquals(CurrentAccount, account))
        {
            CurrentAccount = Accounts.FirstOrDefault();
        }

        Save();
    }

    /// <summary>
    /// Generates the same offline UUID format used by Minecraft for offline-mode players.
    /// </summary>
    public static string CreateOfflineUuid(string username)
    {
        var hash = MD5.HashData(Encoding.UTF8.GetBytes("OfflinePlayer:" + username));
        hash[6] = (byte)((hash[6] & 0x0F) | 0x30);
        hash[8] = (byte)((hash[8] & 0x3F) | 0x80);
        var hex = Convert.ToHexString(hash).ToLowerInvariant();
        return $"{hex[..8]}-{hex[8..12]}-{hex[12..16]}-{hex[16..20]}-{hex[20..32]}";
    }

    private void Load()
    {
        _loading = true;
        try
        {
            if (File.Exists(_accountsPath))
            {
                var json = File.ReadAllText(_accountsPath);
                var file = JsonSerializer.Deserialize<AccountFile>(json, JsonOptions);
                if (file is not null)
                {
                    foreach (var account in file.Accounts.Where(a => !string.IsNullOrWhiteSpace(a.Name)))
                    {
                        Accounts.Add(new OfflineAccount
                        {
                            Name = account.Name,
                            Uuid = string.IsNullOrWhiteSpace(account.Uuid)
                                ? CreateOfflineUuid(account.Name)
                                : account.Uuid,
                        });
                    }

                    CurrentAccount = Accounts.FirstOrDefault(
                        a => string.Equals(a.Uuid, file.SelectedUuid, StringComparison.OrdinalIgnoreCase))
                        ?? Accounts.FirstOrDefault();
                }
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"No se pudieron cargar las cuentas offline: {ex}");
        }
        finally
        {
            _loading = false;
        }
    }

    private void Save()
    {
        try
        {
            Directory.CreateDirectory(DataDirectory);
            var file = new AccountFile
            {
                Accounts = Accounts.ToList(),
                SelectedUuid = CurrentAccount?.Uuid,
            };
            var json = JsonSerializer.Serialize(file, JsonOptions);
            File.WriteAllText(_accountsPath, json);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"No se pudieron guardar las cuentas offline: {ex}");
        }
    }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
    };
}
