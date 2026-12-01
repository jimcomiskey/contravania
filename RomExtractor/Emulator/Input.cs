public class Input {
    private byte controllerState = 0;
    private byte controllerShift = 0;

    // Bits: 0 A, 1 B, 2 Select, 3 Start, 4 Up, 5 Down, 6 Left, 7 Right
    public void SetState(byte state) {
        controllerState = state;
    }

    public void Write4016(byte value) {
        if ((value & 1) != 0) {
            controllerShift = controllerState;
        }
    }

    public byte Read4016() {
        byte result = (byte)(controllerShift & 1);
        controllerShift >>= 1;
        return result;
    }
}
