const int NUM_FSRS = 4;

int fsrPins[NUM_FSRS] = { A0, A1, A4, A5 };
float fsrReadings[NUM_FSRS];
float voltages[NUM_FSRS];
float weightLbs[NUM_FSRS];

const float calibrationSlopes[NUM_FSRS] = { 0.031, 0.03, 0.031, 0.03 };
const float calibrationIntercepts[NUM_FSRS] = { 0.0, -1.0, -1.7, -1.0 };

const int COL_WIDTH = 8;  // width of each value column, including the comma

// Fixed-size command buffer keeps serial handling non-blocking.
char command[32];
int commandLength = 0;
bool commandOverflow = false;

void handleSerialCommands() {
  while (Serial.available() > 0) {
    char received = Serial.read();
    if (received == '\n') {
      command[commandLength] = '\0';
      if (!commandOverflow && strcmp(command, "MANOS_MUSICALES_HELLO") == 0) {
        Serial.println("MANOS_MUSICALES_CONTROLLER_V1");
      }
      commandLength = 0;
      commandOverflow = false;
    } else if (received != '\r') {
      if (commandLength < sizeof(command) - 1) {
        command[commandLength++] = received;
      } else {
        commandOverflow = true;
      }
    }
  }
}

// Prints "Label = v1,      v2,      v3,      v4" with left-aligned columns
void printRow(const char *label, const float *vals, int decimals) {
  char buf[16];

  Serial.print(label);
  Serial.print(" = ");

  for (int i = 0; i < NUM_FSRS; i++) {
    dtostrf(vals[i], 0, decimals, buf);    // format number, no padding
    Serial.print(buf);

    int used = strlen(buf);
    if (i < NUM_FSRS - 1) {
      Serial.print(",");
      used++;
      for (int p = used; p < COL_WIDTH; p++) Serial.print(' ');
    }
  }
  Serial.println();
}

void printRowSimple(const float *vals) {
  for (int i = 0; i < NUM_FSRS; i++) {
    Serial.print(vals[i]);
    if (i < NUM_FSRS - 1) {
      Serial.print(",");
    }
  }
  Serial.println();
}

void setup() {
  Serial.begin(9600);
  for (int i = 0; i < NUM_FSRS; i++) {
    pinMode(fsrPins[i], INPUT);
  }
}

void loop() {
  handleSerialCommands();
  for (int i = 0; i < NUM_FSRS; i++) {
    fsrReadings[i] = analogRead(fsrPins[i]);
    voltages[i] = (fsrReadings[i] * 5.0) / 1023.0;
    weightLbs[i] = calibrationSlopes[i] * fsrReadings[i] + calibrationIntercepts[i];
  }

  // printRow("Analog ", fsrReadings, 0);
  // printRow("Voltage", voltages, 2);
  // printRow("Weight ", weightLbs, 2);
  printRowSimple(weightLbs);
  // Serial.println();   // blank line between samples

  delay(100);
}
