using WakeDog;

if (args is not [var model])
{
    Console.Error.WriteLine("Usage: dotnet run my_word.onnx");
    return 2;
}

using var listener = new WakeWordListener(new WakeWord(model));

listener.Detected += detection =>
{
    // Your code goes here.
    Console.WriteLine($"Heard {detection.Word} ({detection.Score:0.00})");
};
listener.StateChanged += state => Console.WriteLine(state);

listener.Start();
Console.WriteLine("Say your word. Press Enter to stop.");
Console.ReadLine();
return 0;
