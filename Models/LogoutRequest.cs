using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;

namespace UserManagementApp.Models
{
    public class LogoutRequest
    {
        [JsonPropertyName("refreshToken")]
        public string? RefreshToken { get; set; }
    }

    public class Category : INotifyPropertyChanged
    {
        public string Name { get; set; }
        private bool _isSelected;
        public bool IsSelected
        {
            get => _isSelected;
            set
            {
                if (_isSelected == value) return;
                _isSelected = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    public class FoodItem
    {
        public string Name { get; set; }
        public decimal Price { get; set; }
        public double Rating { get; set; }
        public string ImageUrl { get; set; }
        public int DeliveryTime { get; set; }
        public double DistanceKm { get; set; }
        public decimal? OfferPrice { get; set; }
        public List<string> Tags { get; set; }
        public string DeliveryInfo =>
            $"{DeliveryTime}–{DeliveryTime + 5} mins • {DistanceKm:F1} km";
    }


}
