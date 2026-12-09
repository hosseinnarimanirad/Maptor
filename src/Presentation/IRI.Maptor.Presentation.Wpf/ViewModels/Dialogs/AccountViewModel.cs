using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using IRI.Maptor.Core.Common.Services;
using IRI.Maptor.Presentation.Wpf.Services;
using IRI.Maptor.Core.Spatial.Services.Google;
using IRI.Maptor.Core.Security.Services.Google;
using IRI.Maptor.Core.Common.Contracts.Google;
using IRI.Maptor.Presentation.Core;
using IRI.Maptor.Presentation.Core.Localization;
using IRI.Maptor.Presentation.Core.Models.Security;
using IRI.Maptor.Presentation.Core.Properties;

namespace IRI.Maptor.Presentation.Wpf.ViewModels.Dialogs;

public class AccountViewModel : DialogViewModelBase
{
    public AccountViewModel(AuthenticationType type, IDialogService dialogService)
    {
        Type = type;

        DialogService = dialogService;
    }

    #region Actions & Funcs

    //login
    public Func<IUserEmailPassword, Task<bool>> RequestAuthenticateAsync;

    /// <summary>
    /// The cancellable sign-in; when set it is used instead of <see cref="RequestAuthenticateAsync"/>, and the
    /// login shows <see cref="IsSigningIn"/> instead of <see cref="IsBusy"/>, with Cancel and a time limit
    /// (<see cref="SignInTimeout"/>). The token is cancelled by the user or by the time limit. The app must
    /// pass it to its HTTP call and throw <see cref="OperationCanceledException"/> (e.g.
    /// <c>ThrowIfCancellationRequested</c>) before it applies anything it got back (token, user, settings),
    /// so a sign-in the user cancelled never completes behind their back.
    /// </summary>
    public Func<IUserEmailPassword, CancellationToken, Task<bool>> RequestAuthenticateCancellableAsync;

    public Action<Response<GoogleOAuthUserInfoResult>> RequestLoginWithGoogleOAuth;

    public Action RequestLoginAsGuest;

    //sign out/sign up
    public Action<INewUserEmailPassword> RequestSignUp;

    public Action RequestSignOut;

    //password
    public Action<IHaveEmail> RequestHandleForgetPassword;

    public Action RequestResetPassword;

    public Func<IChangePassword, Task> RequestChangePassword;

    //other
    public Action<IHaveEmail> RequestVerifyEmailAddress;

    public Action RequestShowTermsOfUse;

    //dialog
    public Action<SignUpDialogViewModel> RequestShowSignUpDialogView;

    //public Action<ChangePasswordDialogViewModel> RequestShowChangePasswordDialogView;

    #endregion

    public delegate void SignInChangeHandler(CustomEventArgs<bool> args);

    public event SignInChangeHandler SignInChanged;

    #region Properties

    private bool _isBusy;

    public bool IsBusy
    {
        get { return _isBusy; }
        set
        {
            if (value == true)
            {
                SignUpMessage = string.Empty;
                LoginMessage = string.Empty;
                LoginNotice = string.Empty;
            }

            _isBusy = value;
            RaisePropertyChanged();
        }
    }

    public AuthenticationType Type { get; private set; }

    //private string _termsOfUseWebPageUrl;

    //public string TermsOfUseWebPageUrl
    //{
    //    get { return _termsOfUseWebPageUrl; }
    //    set
    //    {
    //        _termsOfUseWebPageUrl = value;
    //        RaisePropertyChanged();
    //    }
    //}

    private bool _isSignedIn;

    public bool IsSignedIn
    {
        get { return _isSignedIn; }
        set
        {
            _isSignedIn = value;
            RaisePropertyChanged();

            SignInChanged?.Invoke(new CustomEventArgs<bool>(value));
        }
    }


    private bool _confirmTermOfUser;

    public bool ConfirmTermOfUser
    {
        get { return _confirmTermOfUser; }
        set
        {
            _confirmTermOfUser = value;
            RaisePropertyChanged();
        }
    }

    private string _signUpMessage;

    public string SignUpMessage
    {
        get { return _signUpMessage; }
        set
        {
            _signUpMessage = value?.Trim(Environment.NewLine.ToCharArray());
            RaisePropertyChanged();
            RaisePropertyChanged(nameof(HasSignUpMessage));
        }
    }

    public bool HasSignUpMessage
    {
        get { return SignUpMessage?.Length > 0; }
    }

    private string _loginMessage;

    public string LoginMessage
    {
        get { return _loginMessage; }
        set
        {
            _loginMessage = value?.Trim(Environment.NewLine.ToCharArray());
            RaisePropertyChanged();
            RaisePropertyChanged(nameof(HasLoginMessage));
        }
    }

    public bool HasLoginMessage => LoginMessage?.Length > 0;

    #endregion

    #region Properties (Cancellable sign-in)

    /// <summary>How long a cancellable sign-in may take before it is given up as timed out.</summary>
    public TimeSpan SignInTimeout { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>After this long a cancellable sign-in shows the "server is responding slowly" hint.</summary>
    public TimeSpan SlowSignInDelay { get; set; } = TimeSpan.FromSeconds(8);

    private bool _isSigningIn;

    /// <summary>A cancellable sign-in is waiting for the server.</summary>
    public bool IsSigningIn
    {
        get { return _isSigningIn; }
        private set
        {
            _isSigningIn = value;
            RaisePropertyChanged();
        }
    }

    private bool _isSlowSignIn;

    /// <summary>The sign-in has taken longer than <see cref="SlowSignInDelay"/>.</summary>
    public bool IsSlowSignIn
    {
        get { return _isSlowSignIn; }
        private set
        {
            _isSlowSignIn = value;
            RaisePropertyChanged();
        }
    }

    private string _loginNotice;

    /// <summary>A neutral message on the login form (not an error), e.g. "Sign-in cancelled".</summary>
    public string LoginNotice
    {
        get { return _loginNotice; }
        set
        {
            _loginNotice = value;
            RaisePropertyChanged();
            RaisePropertyChanged(nameof(HasLoginNotice));
        }
    }

    public bool HasLoginNotice => LoginNotice?.Length > 0;


    #endregion

    #region Properties (Mode)

    private bool _isForgetPasswordMode;
    public bool IsForgetPasswordMode
    {
        get { return _isForgetPasswordMode; }
        set
        {
            if (_isForgetPasswordMode == value)
                return;

            _isForgetPasswordMode = value;
            RaisePropertyChanged();

            if (value)
            {
                SetMode(nameof(IsForgetPasswordMode));
            }
        }
    }


    private bool _isRegisterMode;
    public bool IsRegisterMode
    {
        get { return _isRegisterMode; }
        set
        {
            if (_isRegisterMode == value)
                return;

            _isRegisterMode = value;
            RaisePropertyChanged();

            if (value)
            {
                SetMode(nameof(IsRegisterMode));
            }
        }
    }


    private bool _isNormalMode = true;
    public bool IsLoginMode
    {
        get { return _isNormalMode; }
        set
        {
            if (_isNormalMode == value)
                return;

            _isNormalMode = value;
            RaisePropertyChanged();

            if (value)
            {
                SetMode(nameof(IsLoginMode));
            }
        }
    }


    private bool _isEmailVerificationMode;
    public bool IsEmailVerificationMode
    {
        get { return _isEmailVerificationMode; }
        set
        {
            if (_isEmailVerificationMode == value)
                return;

            _isEmailVerificationMode = value;
            RaisePropertyChanged();

            if (value)
            {
                SetMode(nameof(IsEmailVerificationMode));
            }
        }
    }


    private bool _isSetPasswordMode;
    public bool IsSetPasswordMode
    {
        get { return _isSetPasswordMode; }
        set
        {
            if (_isSetPasswordMode == value)
                return;

            _isSetPasswordMode = value;
            RaisePropertyChanged();

            if (value)
            {
                SetMode(nameof(IsSetPasswordMode));
            }
        }
    }


    private bool _isChangePasswordMode;
    public bool IsChangePasswordMode
    {
        get { return _isChangePasswordMode; }
        set
        {
            if (value == _isChangePasswordMode)
                return;

            _isChangePasswordMode = value;
            RaisePropertyChanged();

            if (value)
            {
                SetMode(nameof(IsChangePasswordMode));
            }
        }
    }

    /// <summary>
    /// e.g. an app needs a tab to show settings 
    /// such as default baseUrl at startup
    /// </summary>
    private bool _isSettingsMode;
    public bool IsSettingsMode
    {
        get { return _isSettingsMode; }
        set
        {
            if (value == _isSettingsMode)
                return;

            _isSettingsMode = value;
            RaisePropertyChanged();

            if (value)
            {
                SetMode(nameof(IsSettingsMode));
            }
        }
    }


    #endregion

    #region Private Methods

    private void SetMode(string modeTitle)
    {
        IsForgetPasswordMode = nameof(IsForgetPasswordMode) == modeTitle;
        IsRegisterMode = nameof(IsRegisterMode) == modeTitle;
        IsLoginMode = nameof(IsLoginMode) == modeTitle;
        IsEmailVerificationMode = nameof(IsEmailVerificationMode) == modeTitle;
        IsSetPasswordMode = nameof(IsSetPasswordMode) == modeTitle;
        IsChangePasswordMode = nameof(IsChangePasswordMode) == modeTitle;
        IsSettingsMode = nameof(IsSettingsMode) == modeTitle;
    }

    #endregion

    #region Commands

    //****************************************************   Login  *****************************************************
    private RelayCommand _loginCommand;
    public RelayCommand LoginCommand
    {
        get
        {
            if (_loginCommand == null)
            {
                _loginCommand = new RelayCommand(Login);
            }

            return _loginCommand;
        }
    }

    //****************************************************   Cancel Login  **********************************************
    private RelayCommand _cancelLoginCommand;

    /// <summary>Stops a cancellable sign-in (Cancel button, Esc); does nothing when none is running.</summary>
    public RelayCommand CancelLoginCommand
    {
        get
        {
            if (_cancelLoginCommand == null)
            {
                _cancelLoginCommand = new RelayCommand(param => _signInCancellation?.Cancel());
            }

            return _cancelLoginCommand;
        }
    }

    //****************************************************   Check Server Address  **************************************
    private RelayCommand _checkServerAddressCommand;

    /// <summary>The slow-sign-in hint's link: stops the sign-in and opens the server tab.</summary>
    public RelayCommand CheckServerAddressCommand
    {
        get
        {
            if (_checkServerAddressCommand == null)
            {
                _checkServerAddressCommand = new RelayCommand(param =>
                {
                    _signInCancellation?.Cancel();

                    IsSettingsMode = true;
                });
            }

            return _checkServerAddressCommand;
        }
    }

    //****************************************************   Login Guest  ***********************************************
    private RelayCommand _loginGuestCommand;
    public RelayCommand LoginGuestCommand
    {
        get
        {
            if (_loginGuestCommand == null)
            {
                _loginGuestCommand = new RelayCommand(param =>
                {
                    RequestLoginAsGuest?.Invoke();

                    DialogResult = true;
                });
            }

            return _loginGuestCommand;
        }
    }

    //****************************************************   Login Google OAuth  ****************************************
    private RelayCommand _loginWithGoogleOAuthCommand;
    public RelayCommand LoginWithGoogleOAuthCommand
    {
        get
        {
            if (_loginWithGoogleOAuthCommand == null)
            {
                _loginWithGoogleOAuthCommand = new RelayCommand(async param =>
                {
                    var result = await GoogleOAuthService.RunOAuth2();

                    RequestLoginWithGoogleOAuth?.Invoke(result);

                });
            }

            return _loginWithGoogleOAuthCommand;
        }
    }



    //sign out/sign up

    //****************************************************   Sign Up  ***************************************************
    private RelayCommand _signUpCommand;
    public RelayCommand SignUpCommand
    {
        get
        {
            if (_signUpCommand == null)
            {
                _signUpCommand = new RelayCommand(param => RequestSignUp?.Invoke(param as INewUserEmailPassword));
            }

            return _signUpCommand;
        }
    }


    //****************************************************   Sign Out  **************************************************
    private RelayCommand _signOutCommand;
    public RelayCommand SignOutCommand
    {
        get
        {
            if (_signOutCommand == null)
            {
                _signOutCommand = new RelayCommand(param => RequestSignOut?.Invoke());
            }

            return _signOutCommand;
        }
    }



    //password

    //****************************************************   Reset Password  ********************************************
    private RelayCommand _resetPasswordCommand;
    public RelayCommand ResetPasswordCommand
    {
        get
        {
            if (_resetPasswordCommand == null)
            {
                _resetPasswordCommand = new RelayCommand(param =>
                {
                    RequestResetPassword?.Invoke();
                });
            }

            return _resetPasswordCommand;
        }
    }


    //****************************************************   Forget Password  *******************************************
    private RelayCommand _handleForgetPasswordCommand;
    public RelayCommand HandleForgetPasswordCommand
    {
        get
        {
            if (_handleForgetPasswordCommand == null)
            {
                _handleForgetPasswordCommand = new RelayCommand(param =>
                {
                    RequestHandleForgetPassword?.Invoke(param as IHaveEmail);
                });
            }

            return _handleForgetPasswordCommand;
        }
    }


    //****************************************************   Change Password  *******************************************
    private RelayCommand _changePasswordCommand;
    public RelayCommand ChangePasswordCommand
    {
        get
        {
            if (_changePasswordCommand == null)
            {
                _changePasswordCommand = new RelayCommand(async param =>
                {
                    try
                    {
                        if (RequestChangePassword != null)
                            await RequestChangePassword.Invoke(param as IChangePassword);
                    }
                    catch (Exception ex)
                    {
                        LoginMessage = ex.Message;
                    }
                });
            }

            return _changePasswordCommand;
        }
    }



    //****************************************************   Show Dialog Sign Up  ***************************************
    //private RelayCommand _showSignUpDialogViewCommand;
    //public RelayCommand ShowSignUpDialogViewCommand
    //{
    //    get
    //    {
    //        if (_showSignUpDialogViewCommand == null)
    //        {
    //            //owner window should be passed via param
    //            //sample: CommandParameter="{Binding RelativeSource={RelativeSource Mode=FindAncestor, AncestorType={x:Type esiDb:Shell}}}"
    //            _showSignUpDialogViewCommand = new RelayCommand(async param =>
    //            {
    //                var model = await DialogService.ShowUserNameSignUpDialogAsync(param);

    //                if (model == null)
    //                {
    //                    return;
    //                }

    //                try
    //                {
    //                    RequestShowSignUpDialogView?.Invoke(model);

    //                    await DialogService.ShowMessageAsync("کاربر جدید با موفقیت اضافه شد", "پیغام", param);
    //                }
    //                catch (Exception ex)
    //                {
    //                    await DialogService.ShowMessageAsync(ex.Message, "خطا", param);
    //                }

    //            });
    //        }

    //        return _showSignUpDialogViewCommand;
    //    }
    //}


    //other
    private RelayCommand _verifyEmailAddressCommand;
    public RelayCommand VerifyEmailAddressCommand
    {
        get
        {
            if (_verifyEmailAddressCommand == null)
            {
                _verifyEmailAddressCommand = new RelayCommand(param =>
                {
                    RequestVerifyEmailAddress?.Invoke(param as IHaveEmail);
                });
            }

            return _verifyEmailAddressCommand;
        }
    }


    private RelayCommand _goToTermsOfUserWebPage;
    public RelayCommand GoToTermsOfUserWebPage
    {
        get
        {
            if (_goToTermsOfUserWebPage == null)
            {
                _goToTermsOfUserWebPage = new RelayCommand(param =>
                {
                    //System.Diagnostics.Process.Start(TermsOfUseWebPageUrl);
                    RequestShowTermsOfUse?.Invoke();
                });
            }

            return _goToTermsOfUserWebPage;
        }
    }


    private RelayCommand _clearInputValuesCommand;
    public RelayCommand ClearInputValuesCommand
    {
        get
        {
            if (_clearInputValuesCommand == null)
            {
                _clearInputValuesCommand = new RelayCommand(param =>
                {
                    var view = param as ISecurityBase;

                    if (view != null)
                    {
                        view.ClearInputValues();
                    }
                });
            }

            return _clearInputValuesCommand;
        }
    }


    private RelayCommand _showChangePasswordDialogCommand;
    public RelayCommand ShowChangePasswordDialogCommand
    {
        get
        {
            if (_showChangePasswordDialogCommand == null)
            {
                // The dialog performs the change and shows any failure itself; the old password is
                // verified by the server as part of the change (no second sign-in, which would open
                // a new server session and count a mistyped password as a failed login).
                _showChangePasswordDialogCommand = new RelayCommand(async param =>
                {
                    if (DialogService is null || RequestChangePassword is null)
                        return;

                    var viewModel = ChangePasswordDialogViewModel.CreateForChange(RequestChangePassword);

                    var result = await DialogService.ShowChangePasswordDialog(param, viewModel);

                    if (result?.IsOk == true)
                    {
                        await DialogService.ShowMessageAsync(
                            LocalizationManager.Instance[nameof(Resources.dialog_changePassword_success)], null, param);
                    }
                });
            }

            return _showChangePasswordDialogCommand;
        }
    }

    #endregion


    //****************************************************   Show Dialog Change Password  *******************************
    //private RelayCommand _showChangePasswordDialogViewCommand;

    //public RelayCommand ShowChangePasswordDialogCommand
    //{
    //    get
    //    {
    //        if (_showChangePasswordDialogViewCommand == null)
    //        {
    //            _showChangePasswordDialogViewCommand = new RelayCommand(async param =>
    //            {

    //                var viewModel = await DialogService?.ShowChangePasswordDialog(param, ihp =>
    //                {
    //                    var parameter = new SimpleUserEmailPasswordModel(ihp.Password) { UserNameOrEmail = UserName };

    //                    return RequestAuthenticate?.Invoke(parameter) == true;
    //                });

    //                await ChangePassword(viewModel, param);
    //            });
    //        }

    //        return _showChangePasswordDialogViewCommand;
    //    }
    //}



    #region Commands (Go To Mode)

    private RelayCommand _goToLoginModeCommand;
    public RelayCommand GoToLoginModeCommand
    {
        get
        {
            if (_goToLoginModeCommand == null)
                _goToLoginModeCommand = new RelayCommand(param => IsLoginMode = true);

            return _goToLoginModeCommand;
        }
    }


    private RelayCommand _goToRegisterModeCommand;
    public RelayCommand GoToRegisterModeCommand
    {
        get
        {
            if (_goToRegisterModeCommand == null)
                _goToRegisterModeCommand = new RelayCommand(param => IsRegisterMode = true);

            return _goToRegisterModeCommand;
        }
    }


    private RelayCommand _gotoForgetPasswordModeCommand;
    public RelayCommand GoToForgetPasswordModeCommand
    {
        get
        {
            if (_gotoForgetPasswordModeCommand == null)
                _gotoForgetPasswordModeCommand = new RelayCommand(param => IsForgetPasswordMode = true);

            return _gotoForgetPasswordModeCommand;
        }
    }


    private RelayCommand _gotoEmailVerificationModeCommand;
    public RelayCommand GotoEmailVerificationModeCommand
    {
        get
        {
            if (_gotoEmailVerificationModeCommand == null)
                _gotoEmailVerificationModeCommand = new RelayCommand(param => IsEmailVerificationMode = true);

            return _gotoEmailVerificationModeCommand;
        }
    }


    private RelayCommand _goToChangePasswordModeCommand;
    public RelayCommand GoToChangePasswordModeCommand
    {
        get
        {
            if (_goToChangePasswordModeCommand == null)
                _goToChangePasswordModeCommand = new RelayCommand(param => IsChangePasswordMode = true);

            return _goToChangePasswordModeCommand;
        }
    }


    private RelayCommand _goToSetPasswordModeCommand;
    public RelayCommand GoToSetPasswordModeCommand
    {
        get
        {
            if (_goToSetPasswordModeCommand == null)
                _goToSetPasswordModeCommand = new RelayCommand(param => IsSetPasswordMode = true);

            return _goToSetPasswordModeCommand;
        }
    }


    private RelayCommand _goToSettingsModeCommand;
    public RelayCommand GoToSettingsModeCommand
    {
        get
        {
            if (_goToSettingsModeCommand == null)
                _goToSettingsModeCommand = new RelayCommand(param => IsSettingsMode = true);

            return _goToSettingsModeCommand;
        }
    }

    #endregion


    private CancellationTokenSource? _signInCancellation;

    private int _signInAttempt;

    protected async void Login(object parameter)
    {
        if (RequestAuthenticateCancellableAsync != null)
        {
            await SignInCancellableAsync(parameter as IUserEmailPassword);

            return;
        }

        try
        {
            IsBusy = true;

            var passContainer = parameter as IUserEmailPassword;

            if (passContainer != null)
            {
                //this.Password = passContainer.Password;                

                if (RequestAuthenticateAsync != null)
                {
                    if (await RequestAuthenticateAsync(passContainer) != true)
                    {
                        IsSignedIn = false;

                        passContainer.ClearInputValues();
                        passContainer.Password.Clear();
                    }
                    else
                    {
                        IsSignedIn = true;

                        DialogResult = true;
                    }
                }
            }
            else
            {
                passContainer.ClearInputValues();
            }
        }
        catch (Exception ex)
        {

        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    /// Sign-in with Cancel and a time limit. Only the button shows progress (<see cref="IsSigningIn"/>), so the
    /// window stays usable for Cancel. A cancelled or timed-out sign-in keeps what the user typed, so a retry
    /// is one click; a refused one clears the password, as before.
    /// </summary>
    private async Task SignInCancellableAsync(IUserEmailPassword? input)
    {
        // Enter on the busy button still reaches the command
        if (input is null || IsSigningIn)
            return;

        using var userCancellation = new CancellationTokenSource();
        using var timeout = new CancellationTokenSource(SignInTimeout);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(userCancellation.Token, timeout.Token);

        _signInCancellation = userCancellation;

        var attempt = ++_signInAttempt;

        LoginMessage = string.Empty;
        LoginNotice = string.Empty;
        IsSlowSignIn = false;
        IsSigningIn = true;

        _ = ShowSlowSignInHintAsync(attempt);

        try
        {
            if (await RequestAuthenticateCancellableAsync(input, linked.Token))
            {
                IsSignedIn = true;

                DialogResult = true;
            }
            else
            {
                IsSignedIn = false;

                input.ClearInputValues();
                input.Password?.Clear();
            }
        }
        catch (OperationCanceledException) when (userCancellation.IsCancellationRequested)
        {
            LoginNotice = LocalizationManager.Instance[nameof(Resources.login_progress_cancelled)];
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested)
        {
            LoginMessage = string.Format(
                LocalizationManager.Instance[nameof(Resources.login_progress_timedOut)],
                LocalizationManager.GetLocalizedNumberString((int)SignInTimeout.TotalSeconds));
        }
        catch (Exception ex)
        {
            // the apps report their own failures; this is only what slipped past them
            Trace.TraceError($"Sign-in failed: {ex}");

            if (!HasLoginMessage)
                LoginMessage = ex.Message;
        }
        finally
        {
            _signInCancellation = null;

            IsSigningIn = false;
            IsSlowSignIn = false;
        }
    }

    private async Task ShowSlowSignInHintAsync(int attempt)
    {
        await Task.Delay(SlowSignInDelay);

        // only the sign-in that started this wait, and only while it is still waiting
        if (attempt == _signInAttempt && IsSigningIn)
            IsSlowSignIn = true;
    }

}
