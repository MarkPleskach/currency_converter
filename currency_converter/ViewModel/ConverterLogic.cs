using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using System.Globalization;
using Microsoft.Maui.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System.Collections.Generic;

namespace currency_converter.ViewModel;

public class CurrencyItem
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public decimal Value { get; set; }
    public int Nominal { get; set; }
    public string Display => $"{Code} — {Name}";
}

public partial class ConverterLogic : ObservableObject
{
    private static readonly HttpClient _http = new();
    private const string DateFormat = "yyyy-MM-dd";
    private const int MaxDaysBack = 30;
    private static readonly Dictionary<DateTime, CbrResponse> _cache = new();

    public ObservableCollection<CurrencyItem> Currencies { get; } = new();

    [ObservableProperty]
    private CurrencyItem? fromCurrency;

    [ObservableProperty]
    private CurrencyItem? toCurrency;

    [ObservableProperty] 
    private string amount = "1"; ////

    [ObservableProperty]
    private string result = "Загрузка курсов...";

    [ObservableProperty]
    private bool isLoading = false;

    [ObservableProperty]
    private DateTime selectedDate = DateTime.Today;

    [ObservableProperty]
    private string actualDateInfo = string.Empty;

    public ConverterLogic()
    {
        LoadSavedData();
        _ = LoadRatesAsync();
    }

    private void LoadSavedData()
    {
        // Загружаем сохранённую дату
        if (Preferences.ContainsKey("SelectedDate"))
        {
            var savedDate = Preferences.Get("SelectedDate", DateTime.Today.ToString(DateFormat));
            if (DateTime.TryParseExact(savedDate, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
            {
                SelectedDate = date;
            }
        }

        // Загружаем сохранённую сумму
        if (Preferences.ContainsKey("Amount"))
        {
            Amount = Preferences.Get("Amount", "1");
        }
    }

    private void SaveData()
    {
        Preferences.Set("SelectedDate", SelectedDate.ToString(DateFormat));
        Preferences.Set("Amount", Amount);

        if (FromCurrency != null)
            Preferences.Set("FromCurrency", FromCurrency.Code);

        if (ToCurrency != null)
            Preferences.Set("ToCurrency", ToCurrency.Code);
    }

    private async Task<CbrResponse?> GetCurrencyRatesAsync(DateTime date)
    {
        //проверяем кэш если данные уже были возвращаемся просто назад
        if (_cache.TryGetValue(date.Date, out var cachedResponse))
        {
            return cachedResponse;
        }

        try
        {
            var url = date.Date == DateTime.Today
                ? "https://www.cbr-xml-daily.ru/daily_json.js"
                : $"https://www.cbr-xml-daily.ru/archive/{date.Year}/{date.Month:00}/{date.Day:00}/daily_json.js";

            //хттп запрос
            var response = await _http.GetStringAsync(url);
            var currencyResponse = JsonSerializer.Deserialize<CbrResponse>(response, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });


            if (currencyResponse != null)
            {
                // Добавляем рубль в список валют, почему то ЦБ не включает рубль в список
                currencyResponse.Valute["RUB"] = new CbrCurrency
                {
                    ID = "R00001",
                    NumCode = "643",
                    CharCode = "RUB",
                    Nominal = 1,
                    Name = "Российский рубль",
                    Value = 1
                };
                
                //сохор в кэш
                _cache[date.Date] = currencyResponse;
            }
            return currencyResponse;
        }
        catch
        {
            int retries = 0;
            DateTime currentDate = date;
            // Если данных на выбранную дату нет, ищем ближайшую предыдущую дату
            do
            {
                retries++;
                currentDate = currentDate.AddDays(-1);

                var previousData = await GetCurrencyRatesAsync(currentDate);

                if (previousData != null)
                {
                    _cache[date.Date] = previousData;
                    return previousData;
                }
            } while (retries < MaxDaysBack); //не более 30 дней назад

            return null;
        }
    }

    public async Task LoadRatesAsync()
    {
        try
        {
            IsLoading = true;
            Result = $"Загрузка курсов на {SelectedDate:dd.MM.yyyy}...";
            ActualDateInfo = string.Empty;

            var data = await GetCurrencyRatesAsync(SelectedDate);

            if (data == null)
            {
                Result = "Не удалось загрузить курсы за последние 30 дней";
                IsLoading = false;
                return;
            }

            // Определяем фактическую дату загруженных данных
            DateTime loadedDate = data.Date;

            // Обрабатываем полученные данные
            ProcessCurrencyData(data, loadedDate);
            IsLoading = false;
        }
        catch (Exception ex)
        {
            Result = $"Ошибка: {ex.Message}";
            IsLoading = false;
        }
    }

    private void ProcessCurrencyData(CbrResponse data, DateTime loadedDate)
    {
        Currencies.Clear();

        // Добавляем валюты из данных
        if (data.Valute != null)
        {
            foreach (var currency in data.Valute.Values)
            {
                Currencies.Add(new CurrencyItem
                {
                    Code = currency.CharCode,
                    Name = currency.Name,
                    Value = currency.Value,
                    Nominal = currency.Nominal
                });
            }
        }

        // Восстанавливаем или устанавливаем валюты по умолчанию
        RestoreOrSetDefaultCurrencies();

        // Устанавливаем информацию о дате курсов
        if (loadedDate != SelectedDate)
        {
            ActualDateInfo = $"Курсы на {loadedDate:dd.MM.yyyy} (ближайший доступный)";
            Result = $"Готово к конвертации. Курсы на {loadedDate:dd.MM.yyyy}";
        }
        else
        {
            ActualDateInfo = $"Курсы на {loadedDate:dd.MM.yyyy}";
            Result = "Готово к конвертации";
        }

        SaveData();
    }

    private void RestoreOrSetDefaultCurrencies()
    {
        // Восстанавливаем FromCurrency
        if (Preferences.ContainsKey("FromCurrency"))
        {
            string fromCode = Preferences.Get("FromCurrency", "USD");
            FromCurrency = Currencies.FirstOrDefault(c => c.Code == fromCode);
        }

        if (FromCurrency == null)
        {
            FromCurrency = Currencies.FirstOrDefault(c => c.Code == "USD") ??
                          Currencies.FirstOrDefault();
        }

        // Восстанавливаем ToCurrency
        if (Preferences.ContainsKey("ToCurrency"))
        {
            string toCode = Preferences.Get("ToCurrency", "RUB");
            ToCurrency = Currencies.FirstOrDefault(c => c.Code == toCode);
        }

        if (ToCurrency == null)
        {
            ToCurrency = Currencies.FirstOrDefault(c => c.Code == "RUB") ??
                        Currencies.LastOrDefault();
        }
    }

    [RelayCommand]
    private void Swap()
    {
        (FromCurrency, ToCurrency) = (ToCurrency, FromCurrency);
        SaveData();

        Convert();
    }

    [RelayCommand]
    private async Task LoadRates()
    {
        await LoadRatesAsync();
    }

    [RelayCommand]
    private void Convert() /////
    {
        if (IsLoading) return;

        if (string.IsNullOrWhiteSpace(Amount))
        {
            Result = "Введите сумму";
            return;
        }

        if (!decimal.TryParse(Amount, out var amount))
        {
            Result = "Неверная сумма";
            return;
        }

        if (FromCurrency == null || ToCurrency == null)
        {
            Result = "Выберите валюты";
            return;
        }

        // Конвертация через рубли
        decimal rub = amount * FromCurrency.Value / FromCurrency.Nominal;
        decimal target = rub * ToCurrency.Nominal / ToCurrency.Value;

        Result = $"{amount} {FromCurrency.Code} = {target:F4} {ToCurrency.Code}";
    }

    partial void OnSelectedDateChanged(DateTime value)
    {
        _ = LoadRatesAsync();
    }

    partial void OnAmountChanged(string value)
    {
        SaveData();
        Convert();
    }

    partial void OnFromCurrencyChanged(CurrencyItem? value)
    {
        if (value != null)
            SaveData();

        Convert();
    }

    partial void OnToCurrencyChanged(CurrencyItem? value)
    {
        if (value != null)
            SaveData();

        Convert();
    }

    public class CbrResponse
    {
        public DateTime Date { get; set; }
        public DateTime PreviousDate { get; set; }
        public string? PreviousURL { get; set; }
        public DateTime Timestamp { get; set; }
        public Dictionary<string, CbrCurrency>? Valute { get; set; }
    }

    public class CbrCurrency
    {
        public string? ID { get; set; }
        public string? NumCode { get; set; }
        public string? CharCode { get; set; }
        public int Nominal { get; set; }
        public string? Name { get; set; }
        public decimal Value { get; set; }
        public decimal Previous { get; set; }
    }
}