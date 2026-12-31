using Dimmer.DimmerLive.Models;
using Dimmer.ViewModel;
using Dimmer.ViewModel.DimmerLiveVM;

namespace Dimmer.Views.DimmerCloud;

public partial class DimmerHomeCenter : ContentPage
{
    private readonly LoginViewModel _loginVM;
    private readonly SessionManagementViewModel _sessionVM;
    private readonly ChatViewModel _chatVM;
    private readonly SocialViewModel _socialVM;
    private IDisposable? _authSub;

    public DimmerHomeCenter(
        LoginViewModel loginViewModel,
        SessionManagementViewModel sessVM,
        ChatViewModel chatVM,
        SocialViewModel socialVM)
    {
        _loginVM = loginViewModel;
        _sessionVM = sessVM;
        _chatVM = chatVM;
        _socialVM = socialVM;

        InitializeComponent();

        // Bind each section directly to its ViewModel (matches x:DataType in XAML)
        HeaderSection.BindingContext = _sessionVM;
        BackupTabView.BindingContext = _sessionVM;
        DevicesTabView.BindingContext = _sessionVM;
        ChatTabView.BindingContext = _chatVM;
        SocialTabView.BindingContext = _socialVM;
        LoginBottomSheet.BindingContext = _loginVM;

    }

    private void MainGrid_Loaded(object sender, EventArgs e)
    {
        _authSub?.Dispose();
        _authSub = _loginVM
            .WhenPropertyChanged(nameof(LoginViewModel.IsAuthenticated), _ => _loginVM.IsAuthenticated)
            .ObserveOn(RxSchedulers.UI)
            .Subscribe(async isAuth =>
            {
                if (!isAuth)
                {
                    LoginBottomSheet.Show();
                    return;
                }

                LoginBottomSheet.Close();
                await _sessionVM.RegisterCurrentDeviceAsync();
                await _sessionVM.LoadRealmBackupsCommand.ExecuteAsync(null);
            });
    }

    private void MainGrid_Unloaded(object sender, EventArgs e)
    {
        _authSub?.Dispose();
        _authSub = null;
    }



    private async void CancelLoginChip_Tap(object sender, HandledEventArgs e)
    {
        LoginBottomSheet.Close();
        await Shell.Current.GoToAsync("//HomePage");
    }

    private async void Avatar_Tapped(object sender, TappedEventArgs e)
    {
        try
        {
            var photos = await MediaPicker.Default.PickPhotosAsync(new MediaPickerOptions() { SelectionLimit = 1 
            ,
            CompressionQuality = 75, PreserveMetaData=true});
            if (photos == null || photos.Count == 0) return;
            var photo = photos[0];

            await using var stream = await photo.OpenReadAsync();
            using var ms = new MemoryStream();
            await stream.CopyToAsync(ms);
            await _sessionVM.UpdateProfilePicture(ms.ToArray());
        }
        catch (Exception ex)
        {
            await Shell.Current.DisplayAlertAsync("Photo Error", ex.Message, "OK");
        }
    }

    private async void CopyReferral_Clicked(object sender, EventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_sessionVM.CurrentReferralCode)) return;
        await Clipboard.Default.SetTextAsync(_sessionVM.CurrentReferralCode);
        _sessionVM.StatusMessage = "Referral code copied!";
    }

    private async void EditDevice_Clicked(object sender, EventArgs e)
    {
        if (sender is not DXButton btn || btn.CommandParameter is not UserDeviceSession dev)
            return;

        var result = await Shell.Current.DisplayPromptAsync(
            "Edit Device Name",
            "Enter new device name",
            "OK",
            "Cancel",
            dev.DeviceName,
            20,
            Keyboard.Text,
            dev.DeviceName);

        if (!string.IsNullOrWhiteSpace(result))
        {
            dev.DeviceName = result;
            await _sessionVM.UpdateDeviceNameAsync(dev);
        }
    }

    private async void MessageFriend_Clicked(object sender, EventArgs e)
    {
        if (sender is not DXButton btn || btn.CommandParameter is not UserModelOnline friend)
            return;

        await _chatVM.FindAndStartChatCommand.ExecuteAsync(friend);
        //SocialTabView.Selecte
    }
}