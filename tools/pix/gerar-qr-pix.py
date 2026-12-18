"""
Gera src/MultiPrint/UI/PixCode.cs: o código Pix "copia e cola" (BR Code estático, valor livre) do botão
"Doe um café" e o QR Code dele, já calculado, para o MultiPrint desenhar sem depender de biblioteca nenhuma.

Uso (na raiz do repositório):
    pip install segno
    python tools/pix/gerar-qr-pix.py

O formato segue o Manual de Padrões para Iniciação do Pix do Banco Central (EMV QRCPS-MPM).
"""
import os
import segno

CHAVE = 'dae98f7e-a81b-4833-935c-66db37a34320'  # chave aleatória
MENSAGEM = 'Doacao MultiPrint'                   # aparece para quem paga; sem acentos, que nem todo banco aceita
IDENTIFICADOR = 'MULTIPRINT'                     # txid: chega junto com o Pix, para separar as doações
NOME = 'DieiTech'                                # até 25 letras; o banco mostra o nome da conta da chave
CIDADE = 'BRASIL'                                # até 15 letras

SAIDA = os.path.join(os.path.dirname(__file__), '..', '..', 'src', 'MultiPrint', 'UI', 'PixCode.cs')


def campo(codigo, valor):
    assert len(valor) <= 99, (codigo, valor)
    return '%02d%02d%s' % (codigo, len(valor), valor)


def crc16(texto):
    crc = 0xFFFF
    for byte in texto.encode('ascii'):
        crc ^= byte << 8
        for _ in range(8):
            crc = ((crc << 1) ^ 0x1021) if crc & 0x8000 else crc << 1
            crc &= 0xFFFF
    return '%04X' % crc


def codigo_pix():
    conta = campo(0, 'br.gov.bcb.pix') + campo(1, CHAVE) + campo(2, MENSAGEM)
    texto = (campo(0, '01') + campo(1, '11') + campo(26, conta) + campo(52, '0000') + campo(53, '986')
             + campo(58, 'BR') + campo(59, NOME) + campo(60, CIDADE) + campo(62, campo(5, IDENTIFICADOR)) + '6304')
    return texto + crc16(texto)


def main():
    pix = codigo_pix()
    qr = segno.make_qr(pix, error='m', boost_error=False)
    linhas = []
    for row in qr.matrix:
        bits = ''.join('1' if m else '0' for m in row)
        linhas.append('%0*X' % ((len(bits) + 3) // 4, int(bits.ljust((len(bits) + 3) // 4 * 4, '0'), 2)))

    cs = ['// Gerado por tools/pix/gerar-qr-pix.py: não edite à mão.',
          'namespace MultiPrint.UI',
          '{',
          '    /// <summary>The Pix of the "Doe um café" button: the key, the copy-and-paste code and its QR code.</summary>',
          '    internal static class PixCode',
          '    {',
          '        public const string Key = "%s";' % CHAVE,
          '',
          '        /// <summary>Shown to whoever pays, in the banks that show it.</summary>',
          '        public const string Message = "%s";' % MENSAGEM,
          '',
          '        /// <summary>Static BR Code with no amount: the payer chooses the value.</summary>',
          '        public const string Payload = "%s";' % pix,
          '',
          '        /// <summary>Modules per side, without the quiet zone.</summary>',
          '        public const int Size = %d;' % len(qr.matrix),
          '',
          '        /// <summary>One row per line, in hex, the first module in the highest bit; 1 is dark.</summary>',
          '        public static readonly string[] Rows =',
          '        {']
    cs += ['            "%s",' % linha for linha in linhas]
    cs += ['        };', '    }', '}', '']
    with open(SAIDA, 'w', encoding='utf-8', newline='\n') as f:
        f.write('\n'.join(cs))
    print('%s\nversão %s-%s, %d módulos' % (pix, qr.version, qr.error, len(qr.matrix)))


if __name__ == '__main__':
    main()
