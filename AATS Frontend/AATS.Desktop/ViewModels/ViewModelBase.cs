using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using AATS.Desktop.Services;
using AATS.Desktop.Models;
using AATS.Desktop.Helpers;

namespace AATS.Desktop.ViewModels
{
    public abstract partial class ViewModelBase : ObservableValidator
    {
        [ObservableProperty] private bool _hasFormError = false;
        [ObservableProperty] private string _formErrorMessage = string.Empty;

        public List<string> Banks => BankHelper.GetBanks();

        // Client Code autocomplete support
        private List<ClientRecord> _allClients = new();
        protected List<ClientRecord> SharedClientsList => _allClients;

        [ObservableProperty] private ObservableCollection<ClientRecord> _clientCodeSuggestions = new();
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(IsAnyDropdownOpen))]
        private bool _isClientCodeDropdownOpen = false;

        [ObservableProperty] private int _highlightedSuggestionIndex = -1;

        partial void OnIsClientCodeDropdownOpenChanged(bool value)
        {
            if (!value)
            {
                HighlightedSuggestionIndex = -1;
            }
        }

        protected bool _isSelectingClient = false;

                // Bank autocomplete support
        [ObservableProperty] private ObservableCollection<string> _bankSuggestions = new();
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(IsAnyDropdownOpen))]
        private bool _isBankDropdownOpen = false;

        // Client Name autocomplete support
        [ObservableProperty] private ObservableCollection<ClientRecord> _clientNameSuggestions = new();
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(IsAnyDropdownOpen))]
        private bool _isClientNameDropdownOpen = false;

        partial void OnIsClientNameDropdownOpenChanged(bool value)
        {
            if (!value)
            {
                HighlightedSuggestionIndex = -1;
            }
        }

        public bool IsAnyDropdownOpen => IsClientCodeDropdownOpen || IsBankDropdownOpen || IsClientNameDropdownOpen;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(SelectedClientCategoryColor))]
        [NotifyPropertyChangedFor(nameof(HasSelectedClientCategory))]
        private ClientRecord? _selectedClient;

        public string SelectedClientCategoryColor => SelectedClient?.CategoryColor ?? "Transparent";
        public bool HasSelectedClientCategory => SelectedClient != null && SelectedClient.CategoryColor != "Transparent";

        [ObservableProperty] private string _selectedClientId = string.Empty;

        private bool _isLoadingClientDocuments = false;

        partial void OnSelectedClientChanged(ClientRecord? value)
        {
            if (value != null && !_isSelectingClient)
            {
                _ = LoadClientDocumentsAndNotifyAsync(value);
            }
        }

        private async System.Threading.Tasks.Task LoadClientDocumentsAndNotifyAsync(ClientRecord client)
        {
            if (client == null || _isLoadingClientDocuments) return;
            _isLoadingClientDocuments = true;

            try
            {
                if (!string.IsNullOrEmpty(client.Id))
                {
                    try
                    {
                        var freshClient = await DataService.Instance.GetClientByIdAsync(client.Id);
                        if (freshClient != null)
                        {
                            client.BrAttachments = freshClient.BrAttachments;
                            client.TinAttachments = freshClient.TinAttachments;
                            client.Form01Attachments = freshClient.Form01Attachments;
                            client.ArticleOfAssociationAttachments = freshClient.ArticleOfAssociationAttachments;
                            client.NicAttachments = freshClient.NicAttachments;
                            
                            if (string.IsNullOrEmpty(client.Email)) client.Email = freshClient.Email;
                            if (string.IsNullOrEmpty(client.Phone)) client.Phone = freshClient.Phone;
                            if (string.IsNullOrEmpty(client.Name)) client.Name = freshClient.Name;
                        }
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"[DEBUG] Error fetching fresh client details: {ex.Message}");
                    }
                }

                await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
                {
                    _isSelectingClient = true;
                    try
                    {
                        OnClientSelected(client);
                    }
                    finally
                    {
                        _isSelectingClient = false;
                    }
                });
            }
            finally
            {
                _isLoadingClientDocuments = false;
            }
        }

        protected virtual void OnClientSelected(ClientRecord client)
        {
            if (client == null) return;
            try
            {
                var clientNameProp = this.GetType().GetProperty("ClientName");
                if (clientNameProp != null && clientNameProp.CanWrite)
                {
                    clientNameProp.SetValue(this, client.Name ?? string.Empty);
                }
                var clientIdProp = this.GetType().GetProperty("ClientId");
                if (clientIdProp != null && clientIdProp.CanWrite)
                {
                    var curVal = clientIdProp.GetValue(this) as string;
                    if (string.IsNullOrEmpty(curVal) || !string.Equals(curVal, client.ClientCode, StringComparison.OrdinalIgnoreCase))
                    {
                        clientIdProp.SetValue(this, client.ClientCode ?? string.Empty);
                    }
                }
                var emailProp = this.GetType().GetProperty("Email");
                if (emailProp != null && emailProp.CanWrite && !string.IsNullOrEmpty(client.Email))
                {
                    emailProp.SetValue(this, client.Email);
                }
                var phoneProp = this.GetType().GetProperty("PhoneNo") ?? this.GetType().GetProperty("Phone");
                if (phoneProp != null && phoneProp.CanWrite && !string.IsNullOrEmpty(client.Phone))
                {
                    phoneProp.SetValue(this, client.Phone);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ViewModelBase] Error auto-populating client fields: {ex.Message}");
            }
        }

        protected async System.Threading.Tasks.Task LoadClientCodesAsync(Func<string>? getClientIdText = null)
        {
            try
            {
                var clients = await DataService.Instance.GetClientsAsync();
                _allClients = clients
                    .Where(c => !string.IsNullOrEmpty(c.ClientCode))
                    .OrderBy(c => c.ClientCode)
                    .ToList();

                // Re-trigger filter in case user started typing before load completed
                var currentText = getClientIdText?.Invoke();
                if (!string.IsNullOrEmpty(currentText))
                {
                    FilterClientCodes(currentText);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error loading client codes: {ex.Message}");
                _allClients = new List<ClientRecord>();
            }
        }

        protected virtual void FilterClientCodes(string? text)
        {
            if (_isSelectingClient) return;

            ClientCodeSuggestions.Clear();
            HighlightedSuggestionIndex = -1;

            if (string.IsNullOrWhiteSpace(text))
            {
                SelectedClient = null;
                IsClientCodeDropdownOpen = false;
                return;
            }
            else
            {
                var filtered = _allClients
                    .Where(c => c.ClientCode!.Contains(text, StringComparison.OrdinalIgnoreCase) || 
                               (c.Name != null && c.Name.Contains(text, StringComparison.OrdinalIgnoreCase)))
                    .ToList();
                foreach (var client in filtered)
                    ClientCodeSuggestions.Add(client);

                var match = _allClients.FirstOrDefault(c => string.Equals(c.ClientCode, text, StringComparison.OrdinalIgnoreCase));
                if (match != null)
                {
                    SelectedClient = match;
                    OnClientSelected(match);
                }
            }

            bool isExactMatch = SelectedClient != null && string.Equals(SelectedClient.ClientCode, text, StringComparison.OrdinalIgnoreCase);
            IsClientCodeDropdownOpen = ClientCodeSuggestions.Count > 0 && !isExactMatch;
        }

        protected void FilterClientNames(string? text)
        {
            if (_isSelectingClient) return;

            ClientNameSuggestions.Clear();
            HighlightedSuggestionIndex = -1;

            if (string.IsNullOrWhiteSpace(text))
            {
                IsClientNameDropdownOpen = false;
                return;
            }
            else
            {
                var filtered = _allClients
                    .Where(c => (c.Name != null && c.Name.Contains(text, StringComparison.OrdinalIgnoreCase)) || 
                               (c.ClientCode != null && c.ClientCode.Contains(text, StringComparison.OrdinalIgnoreCase)))
                    .Take(5)
                    .ToList();
                foreach (var client in filtered)
                    ClientNameSuggestions.Add(client);

                var match = _allClients.FirstOrDefault(c => string.Equals(c.Name, text, StringComparison.OrdinalIgnoreCase));
                if (match != null)
                {
                    SelectedClient = match;
                    OnClientSelected(match);
                }
            }

            bool isExactMatch = SelectedClient != null && string.Equals(SelectedClient.Name, text, StringComparison.OrdinalIgnoreCase);
            IsClientNameDropdownOpen = ClientNameSuggestions.Count > 0 && !isExactMatch;
        }

        protected void FilterBanks(string? text)
        {
            BankSuggestions.Clear();
            var allBanks = BankHelper.GetBanks();

            if (string.IsNullOrWhiteSpace(text))
            {
                foreach (var bank in allBanks)
                    BankSuggestions.Add(bank);
            }
            else
            {
                var filtered = allBanks
                    .Where(b => b.Contains(text, StringComparison.OrdinalIgnoreCase))
                    .ToList();
                foreach (var bank in filtered)
                    BankSuggestions.Add(bank);
            }

            IsBankDropdownOpen = BankSuggestions.Count > 0;
        }

        [CommunityToolkit.Mvvm.Input.RelayCommand]
        public virtual void SelectClientCode(ClientRecord client)
        {
            if (client == null) return;
            _isSelectingClient = true;
            try
            {
                SelectedClient = client;
                SelectedClientId = client.ClientCode ?? string.Empty;
                IsClientCodeDropdownOpen = false;
                OnClientSelected(client);
            }
            finally
            {
                _isSelectingClient = false;
            }

            _ = LoadClientDocumentsAndNotifyAsync(client);
        }

        [CommunityToolkit.Mvvm.Input.RelayCommand]
        public virtual void SelectClientName(ClientRecord client)
        {
            if (client == null) return;
            _isSelectingClient = true;
            try
            {
                SelectedClient = client;
                SelectedClientId = client.ClientCode ?? string.Empty;
                IsClientNameDropdownOpen = false;
                OnClientSelected(client);
            }
            finally
            {
                _isSelectingClient = false;
            }

            _ = LoadClientDocumentsAndNotifyAsync(client);
        }

        [CommunityToolkit.Mvvm.Input.RelayCommand]
        public virtual void SelectBank(string bank)
        {
            // This should be overridden in derived ViewModels
            IsBankDropdownOpen = false;
        }

        protected string GetClientName(string code)
        {
            return _allClients.FirstOrDefault(c => c.ClientCode == code)?.Name ?? string.Empty;
        }
    }
}
