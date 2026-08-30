using System;
using System.IO;

namespace InvoiceMaker.Services
{
    public static class ExcelExportErrorMessage
    {
        private const int SharingViolation = unchecked((int)0x80070020);
        private const int LockViolation = unchecked((int)0x80070021);
        private const int DiskFull = unchecked((int)0x80070070);

        public static string For(Exception error)
        {
            if (error is UnauthorizedAccessException)
                return "선택한 위치에 Excel 파일을 저장할 권한이 없습니다. 다른 폴더를 선택해 주세요.";
            if (error is PathTooLongException)
                return "저장 경로 또는 파일 이름이 너무 깁니다. 더 짧은 이름이나 다른 폴더를 선택해 주세요.";
            if (error is DirectoryNotFoundException)
                return "선택한 저장 폴더를 찾을 수 없습니다. 다른 폴더를 선택해 주세요.";
            if (error is IOException ioError)
            {
                if (ioError.HResult == SharingViolation || ioError.HResult == LockViolation)
                    return "같은 이름의 Excel 파일이 열려 있거나 다른 프로그램에서 사용 중입니다. 파일을 닫거나 다른 이름으로 저장해 주세요.";
                if (ioError.HResult == DiskFull)
                    return "저장 공간이 부족하여 Excel 파일을 저장하지 못했습니다. 공간을 확보한 뒤 다시 시도해 주세요.";
                return "Excel 파일을 저장하는 중 파일 오류가 발생했습니다. 저장 위치와 파일 상태를 확인해 주세요.";
            }
            if (error is ArgumentException || error is NotSupportedException)
                return "저장할 파일 이름 또는 경로가 올바르지 않습니다. 다른 이름이나 폴더를 선택해 주세요.";
            if (error is InvalidOperationException && ContainsKorean(error.Message))
                return error.Message;
            return "Excel 파일을 저장하지 못했습니다. 저장 위치와 파일 이름을 확인한 뒤 다시 시도해 주세요.";
        }

        private static bool ContainsKorean(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return false;
            foreach (var character in text)
            {
                if (character >= '\uAC00' && character <= '\uD7A3') return true;
            }
            return false;
        }
    }
}
