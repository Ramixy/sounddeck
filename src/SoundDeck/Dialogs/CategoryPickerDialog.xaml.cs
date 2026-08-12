using System.Windows;
using SoundDeck.Models;

namespace SoundDeck.Dialogs;

public partial class CategoryPickerDialog : Window
{
    public CategoryPickerDialog(IEnumerable<SoundCategory> categories, Guid currentCategoryId)
    {
        InitializeComponent();
        CategoriesList.ItemsSource = categories;
        CategoriesList.SelectedItem = categories.FirstOrDefault(category => category.Id == currentCategoryId)
                                      ?? categories.FirstOrDefault();
    }

    public SoundCategory? SelectedCategory => CategoriesList.SelectedItem as SoundCategory;

    private void Move_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedCategory is null)
            return;
        DialogResult = true;
    }
}
