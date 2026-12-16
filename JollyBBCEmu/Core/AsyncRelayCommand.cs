using System.Windows.Input;

namespace JollyBBCEmu.Core
{
    public sealed class AsyncRelayCommand(Func<CancellationToken, Task> execute, Action<Exception> onError) : ICommand
    {
        private CancellationTokenSource? _source;
        public event EventHandler? CanExecuteChanged;

        public bool CanExecute(object? parameter) => _source is null;

        public async void Execute(object? parameter)
        {
            if (!CanExecute(parameter))
            {
                return;
            }

            using var source = new CancellationTokenSource();
            _source = source;
            CanExecuteChanged?.Invoke(this, EventArgs.Empty);
            try
            {
                await execute(source.Token);
            }
            catch (OperationCanceledException) when (source.IsCancellationRequested)
            {
            }
            catch (Exception ex)
            {
                onError(ex);
            }
            finally
            {
                _source = null;
                CanExecuteChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        public void Cancel() => _source?.Cancel();
    }
}
